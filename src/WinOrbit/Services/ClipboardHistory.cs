using System.Collections.Specialized;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WinOrbit.Core;

using static WinOrbit.Interop.Native;

namespace WinOrbit.Services;

public enum ClipKind { Text, Link, Image, Files }

public sealed class ClipItem
{
    public ClipKind Kind { get; init; }
    public string Text { get; init; } = "";
    public string[] Files { get; init; } = Array.Empty<string>();
    public byte[]? Png { get; init; }              // full image, compressed
    public BitmapSource? Thumb { get; init; }      // small preview
    public DateTime At { get; set; } = DateTime.Now;
    public bool Pinned { get; set; }

    public string Preview => Kind switch
    {
        ClipKind.Files => Files.Length == 1 ? Path.GetFileName(Files[0]) : Lang.F($"{Files.Length} files"),
        ClipKind.Image => Lang.T("Image"),
        _ => Text.Length > 300 ? Text[..300] : Text
    };
}

/// <summary>
/// Opt-in clipboard history for the island. Windows tells us when the clipboard changes (no polling).
/// History is kept in memory only and disappears when WinOrbit quits; only items the user pins are saved
/// (text only). Content that apps mark as private — password managers set ExcludeClipboardContentFromMonitorProcessing
/// or CanIncludeInClipboardHistory = 0, the same flags Windows' own history honours — is never recorded.
/// </summary>
public sealed class ClipboardHistory
{
    private const int MaxItems = 40, MaxImages = 6, WmClipboardUpdate = 0x031D;

    private readonly Store _store;
    private readonly Func<IslandSettings> _settings;
    private readonly List<ClipItem> _items = new();
    private HwndSource? _window;
    private bool _selfWrite;
    private uint _own;   // the clipboard's number after WinOrbit's own last write
    private long _revision;
    private DispatcherTimer? _forget;
    private static readonly uint ExcludeFormat = RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
    private static readonly uint HistoryFormat = RegisterClipboardFormat("CanIncludeInClipboardHistory");
    private static readonly uint IgnoreFormat = RegisterClipboardFormat("Clipboard Viewer Ignore");

    public event Action? Changed;
    public IReadOnlyList<ClipItem> Items => _settings().ClipboardHistory ? _items : Array.Empty<ClipItem>();
    public bool Listening => _window is not null;

    public ClipboardHistory(Store store, Func<IslandSettings> settings)
    {
        _store = store;
        _settings = settings;
        LoadPins();
    }

    internal void Reload()
    {
        Stop();
        _items.Clear();
        LoadPins();
        Apply();
        Changed?.Invoke();
    }

    private void LoadPins()
    {
        foreach (var pin in _store.Data.ClipPins) _items.Add(new ClipItem { Kind = IsLink(pin) ? ClipKind.Link : ClipKind.Text, Text = pin, Pinned = true });
    }


    /// <summary>Start or stop listening to match the setting.</summary>
    public void Apply()
    {
        var want = _settings().ClipboardHistory;
        if (want && _window is null)
        {
            _window = new HwndSource(new HwndSourceParameters("WinOrbit clipboard") { ParentWindow = new IntPtr(-3), Width = 0, Height = 0, WindowStyle = 0 });   // message-only window
            _window.AddHook(Hook);
            if (!AddClipboardFormatListener(_window.Handle))
            {
                _window.Dispose();
                _window = null;
                Log.Warn("Could not start clipboard history");
                return;
            }
            Log.Info("Clipboard history on");
        }
        else if (!want && _window is not null)
        {
            Stop();
            _items.RemoveAll(i => !i.Pinned);   // turning it off forgets everything that wasn't pinned
            Changed?.Invoke();
            Log.Info("Clipboard history off; unpinned items cleared");
        }
        Expire();
    }

    /// <summary>The copies that are too old to keep. A copy from the future (the clock was set back) counts as new.</summary>
    internal static List<ClipItem> TooOld(IEnumerable<ClipItem> items, int hours, DateTime now) =>
        hours <= 0 ? [] : [.. items.Where(i => !i.Pinned && now - i.At >= TimeSpan.FromHours(hours))];

    /// <summary>Forget what is too old, and wake up again when the next copy will be.</summary>
    internal void Expire()
    {
        _forget?.Stop();
        var (hours, now) = (_settings().ClipboardHours, DateTime.Now);
        if (hours <= 0) return;
        var old = TooOld(_items, hours, now);
        if (old.Count > 0) { _items.RemoveAll(old.Contains); Changed?.Invoke(); }
        if (_items.Where(i => !i.Pinned).Select(i => (DateTime?)i.At).Min() is not { } oldest) return;
        if (_forget is null) { _forget = new DispatcherTimer(DispatcherPriority.Background); _forget.Tick += (_, _) => Expire(); }
        _forget.Interval = TimeSpan.FromSeconds(Math.Clamp((oldest.AddHours(hours) - now).TotalSeconds + 1, 1, 3600));
        _forget.Start();
    }

    /// <summary>The PC was locked or unlocked. A timer stands still while the PC sleeps, so coming back checks the age too.</summary>
    internal void Locked(bool locked)
    {
        if (locked && _settings().ClipboardForgetOnLock) ClearUnpinned();
        else if (!locked) Expire();
    }

    internal void Stop()
    {
        _revision++;
        _selfWrite = false;
        if (_window is null) return;
        RemoveClipboardFormatListener(_window.Handle);
        _window.Dispose();
        _window = null;
    }

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == WmClipboardUpdate)
        {
            long revision = ++_revision;
            if (_selfWrite || GetClipboardSequenceNumber() == _own) return IntPtr.Zero;   // one Copy can be announced more than once
            // Read slightly later: the copying app may still hold the clipboard open.
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => _ = CaptureAsync(revision)));
        }
        return IntPtr.Zero;
    }

    private bool IsPrivate()
    {
        if (IsClipboardFormatAvailable(ExcludeFormat) || IsClipboardFormatAvailable(IgnoreFormat)) return true;
        if (IsClipboardFormatAvailable(HistoryFormat))
        {
            try
            {
                if (Clipboard.GetData("CanIncludeInClipboardHistory") is not MemoryStream ms || ms.Length < 4) return true;
                return BitConverter.ToInt32(ms.ToArray(), 0) == 0;
            }
            catch (COMException) { throw; }   // busy: looked at again in a moment
            catch { return true; }   // can't tell → treat as private
        }
        return false;
    }

    internal static bool CanRead(bool enabled, bool listening, long pending, long current) =>
        enabled && listening && pending == current;

    private async Task CaptureAsync(long revision)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                if (!CanRead(_settings().ClipboardHistory, Listening, revision, _revision) || IsPrivate()) return;
                ClipItem? item = null;
                if (Clipboard.ContainsFileDropList())
                {
                    var files = Clipboard.GetFileDropList().Cast<string>().ToArray();
                    if (files.Length > 0) item = new ClipItem { Kind = ClipKind.Files, Files = files };
                }
                // Text first: cells copied in Excel come with a picture of themselves.
                else if (Clipboard.ContainsText() && Clipboard.GetText() is var text && !string.IsNullOrWhiteSpace(text))
                {
                    if (text.Length <= 100_000) item = new ClipItem { Kind = IsLink(text) ? ClipKind.Link : ClipKind.Text, Text = text };
                }
                else if (Clipboard.ContainsImage())
                {
                    var img = Clipboard.GetImage();
                    if (img is not null) item = FromImage(img);
                }
                if (item is not null && CanRead(_settings().ClipboardHistory, Listening, revision, _revision)) Add(item);
                return;
            }
            catch (COMException ex) { if (attempt < 2) await Task.Delay(60); else Log.WarnOnce("Clipboard busy", ex); }   // clipboard busy
            catch (Exception ex) { Log.Warn("Clipboard read: " + ex.Message); return; }
        }
    }

    private static ClipItem FromImage(BitmapSource img)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(img));
        using var ms = new MemoryStream();
        enc.Save(ms);
        var scale = Math.Min(1.0, 220.0 / Math.Max(1, img.PixelWidth));
        BitmapSource thumb = scale < 1 ? new TransformedBitmap(img, new ScaleTransform(scale, scale)) : img;
        thumb = new WriteableBitmap(thumb);
        thumb.Freeze();
        return new ClipItem { Kind = ClipKind.Image, Png = ms.ToArray(), Thumb = thumb };
    }

    internal static bool IsLink(string text)
    {
        var t = text.Trim();
        return !t.Contains(' ') && !t.Contains('\n') && Uri.TryCreate(t, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps);
    }

    internal void Add(ClipItem item)
    {
        // The same thing again moves to the top instead of duplicating.
        if (_items.Find(i => Same(i, item)) is { } existing) { _items.Remove(existing); existing.At = DateTime.Now; _items.Insert(0, existing); Changed?.Invoke(); return; }
        _items.Insert(0, item);
        var images = _items.Where(i => i.Kind == ClipKind.Image && !i.Pinned).Skip(MaxImages).ToList();
        foreach (var i in images) _items.Remove(i);
        while (_items.Count(i => !i.Pinned) > MaxItems) _items.Remove(_items.Last(i => !i.Pinned));
        Changed?.Invoke();
        if (_forget?.IsEnabled != true) Expire();
    }

    private static bool Same(ClipItem a, ClipItem b) => b.Kind switch
    {
        ClipKind.Files => a.Kind == ClipKind.Files && a.Files.SequenceEqual(b.Files, StringComparer.OrdinalIgnoreCase),
        ClipKind.Image => a.Kind == ClipKind.Image && a.Png.AsSpan().SequenceEqual(b.Png),
        _ => a.Kind is ClipKind.Text or ClipKind.Link && a.Text == b.Text
    };

    /// <summary>Put an item back on the clipboard (it then pastes anywhere with Ctrl+V).</summary>
    public bool Copy(ClipItem item)
    {
        if (!_settings().ClipboardHistory || !_items.Contains(item)) return false;
        try
        {
            _selfWrite = _window is not null;
            switch (item.Kind)
            {
                case ClipKind.Files:
                    var list = new StringCollection(); list.AddRange(item.Files.Where(f => File.Exists(f) || Directory.Exists(f)).ToArray());
                    if (list.Count == 0) return false;
                    Clipboard.SetFileDropList(list); break;
                case ClipKind.Image when item.Png is not null:
                    using (var ms = new MemoryStream(item.Png))
                    {
                        var frame = BitmapFrame.Create(ms, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                        Clipboard.SetImage(frame);
                    }
                    break;
                default: Clipboard.SetText(item.Text); break;
            }
            _items.Remove(item); item.At = DateTime.Now; _items.Insert(0, item);
            Changed?.Invoke();
            return true;
        }
        catch (Exception ex) { Log.Warn("Clipboard write: " + ex.GetType().Name); return false; }
        finally { _own = GetClipboardSequenceNumber(); _selfWrite = false; }
    }

    public void TogglePin(ClipItem item)
    {
        if (!_settings().ClipboardHistory || !_items.Contains(item)) return;
        if (item.Kind is not (ClipKind.Text or ClipKind.Link)) return;   // only text is ever written to disk
        item.Pinned = !item.Pinned;
        if (!item.Pinned) item.At = DateTime.Now;   // its time to be forgotten counts from here
        _store.Data.ClipPins = _items.Where(i => i.Pinned && i.Kind is ClipKind.Text or ClipKind.Link).Select(i => i.Text).ToList();
        _store.SaveData();
        Changed?.Invoke();
        Expire();
    }

    public void Remove(ClipItem item)
    {
        if (!_settings().ClipboardHistory || !_items.Remove(item)) return;
        if (item.Pinned) { _store.Data.ClipPins.Remove(item.Text); _store.SaveData(); }
        Changed?.Invoke();
    }

    public void ClearUnpinned() { _items.RemoveAll(i => !i.Pinned); Changed?.Invoke(); }
}
