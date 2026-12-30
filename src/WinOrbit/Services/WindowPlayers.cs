using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Interop;

using static WinOrbit.Interop.Native;

namespace WinOrbit.Services;

/// <summary>A player found by its window rather than through the Windows media session.</summary>
public sealed record WindowPlayer(IntPtr Hwnd, int Pid, string App, string Title, string Artist, bool Playing)
{
    /// <summary>Its program, without ".exe": tells whether a media session is this same player's.</summary>
    public string Process { get; init; } = "";
    /// <summary>The file being played, when the player tells (classic Media Player) — used for album art.</summary>
    public string? File { get; init; }
    public string Album { get; init; } = "";
    public TimeSpan Position { get; init; }
    /// <summary>When it was at <see cref="Position"/>.</summary>
    public DateTimeOffset At { get; init; }
    /// <summary>How fast it plays: 2 is double speed.</summary>
    public double Rate { get; init; } = 1;
    public TimeSpan Duration { get; init; }
    public bool CanSeek { get; init; }
}

/// <summary>
/// Some popular players don't report to the Windows media session (classic VLC 3 is the big one), so the island
/// would say "Nothing playing". For those, WinOrbit reads the track from the player's own window title, which
/// they all keep up to date ("Artist - Title - VLC media player"), and tells playing from paused by whether that
/// app is producing sound (its own level in the volume mixer). Title changes arrive as Windows events; the level
/// is checked once a second only while such a player is open. Controls use a media-key press, and only when it
/// is certain to reach that player (see <see cref="Control"/>). VLC shows more in its window: the place in the song,
/// its length and a slider (see <see cref="VlcWindow"/>).
/// </summary>
public sealed class WindowPlayers : IDisposable
{
    private sealed record Known(string Process, string App, string? Suffix, string? Prefix);

    private static readonly Known[] Players =
    {
        new("vlc", "VLC", " - VLC media player", null),
        new("foobar2000", "foobar2000", " [foobar2000]", null),
        new("winamp", "Winamp", " - Winamp", null),
        new("PotPlayerMini64", "PotPlayer", " - PotPlayer", null), new("PotPlayerMini", "PotPlayer", " - PotPlayer", null),
        new("mpc-hc64", "MPC-HC", null, null), new("mpc-hc", "MPC-HC", null, null), new("mpc-be64", "MPC-BE", null, null), new("mpc-be", "MPC-BE", null, null),
        new("mpv", "mpv", " - mpv", null),
        new("wmplayer", ClassicName, null, null),   // read through its remoting interface, not its title
    };

    public const string ClassicName = "Windows Media Player";

    public WindowPlayer? Current { get; private set; }
    /// <summary>Raised on the UI thread when the detected track or play state changes.</summary>
    public event Action? Changed;

    private readonly Dispatcher _ui;
    private readonly Func<int, double> _peak;
    private readonly Native.WinEventProc _proc;
    private IntPtr _hookName, _hookDestroy, _hookShow;
    private readonly Dictionary<int, (Known? Player, long At)> _byPid = new();
    private readonly DispatcherTimer _levelTimer;
    private DateTime _lastSound = DateTime.MinValue;

    public WindowPlayers(Dispatcher ui, Func<int, double> peak)
    {
        _ui = ui;
        _peak = peak;
        _proc = OnEvent;
        _levelTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        _levelTimer.Tick += (_, _) => CheckLevel();
    }

    public void Start()
    {
        const uint OutOfContext = 0x0000 | 0x0002;   // WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS
        _hookName = Native.SetWinEventHook(0x800C, 0x800C, IntPtr.Zero, _proc, 0, 0, OutOfContext);    // EVENT_OBJECT_NAMECHANGE
        _hookDestroy = Native.SetWinEventHook(0x8001, 0x8001, IntPtr.Zero, _proc, 0, 0, OutOfContext); // EVENT_OBJECT_DESTROY
        _hookShow = Native.SetWinEventHook(0x8002, 0x8002, IntPtr.Zero, _proc, 0, 0, OutOfContext);    // EVENT_OBJECT_SHOW (classic Media Player opening)
        if (Hub.Power is { } power) power.ScreenChanged += OnScreen;
        ScanAll();
    }


    private void ScanAll()
    {
        WindowPlayer? found = null;
        EnumWindows((h, _) =>
        {
            if (IsWindowVisible(h) && Read(h) is { } p) { found = p; return false; }
            return true;
        }, IntPtr.Zero);
        Set(found);
    }

    private void OnEvent(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (idObject != 0 || idChild != 0 || hwnd == IntPtr.Zero) return;   // window objects only
        if (evt == 0x8001) { if (Current is not null && hwnd == Current.Hwnd) { if (Current.App == ClassicName) _wmpHwnd = IntPtr.Zero; ScanAll(); } return; }
        if (GetAncestor(hwnd, 2) != hwnd) return;                           // top-level windows only (GA_ROOT)
        if (Current is not null && hwnd == Current.Hwnd) { if (Read(hwnd) is { } now) Set(now); else ScanAll(); return; }
        if (Read(hwnd) is { } p) Set(p);
    }

    private Known? PlayerFor(IntPtr hwnd, out int pid)
    {
        Native.GetWindowThreadProcessId(hwnd, out var upid);
        pid = (int)upid;
        // Only for a minute: Windows gives a closed app's number to the next one.
        if (_byPid.TryGetValue(pid, out var seen) && Environment.TickCount64 - seen.At < 60_000) return seen.Player;
        Known? known;
        try
        {
            using var proc = Process.GetProcessById(pid);
            var name = proc.ProcessName;
            known = Players.FirstOrDefault(k => k.Process.Equals(name, StringComparison.OrdinalIgnoreCase));
        }
        catch { known = null; }
        if (_byPid.Count > 500) _byPid.Clear();
        _byPid[pid] = (known, Environment.TickCount64);
        return known;
    }

    private WindowPlayer? Read(IntPtr hwnd)
    {
        var known = PlayerFor(hwnd, out var pid);
        if (known is null) return null;
        if (known.App == ClassicName) return ReadClassic(hwnd, pid);
        if (known.Suffix is null && Native.GetWindow(hwnd, 4) != IntPtr.Zero) return null;   // GW_OWNER: one of its dialogs, not the player
        var parsed = ParseTitle(Native.WindowText(hwnd), known.Suffix, known.App);
        if (parsed is null) return null;
        var read = new WindowPlayer(hwnd, pid, known.App, parsed.Value.Title, parsed.Value.Artist, Current?.Hwnd == hwnd && Current.Playing) { Process = known.Process };
        // Still the same song: what VLC's window said about it stays until it says something new.
        return known.App == "VLC" && Current is { } now && now.Hwnd == hwnd && now.Title == read.Title && now.Artist == read.Artist
            ? now : read;
    }

    /// <summary>
    /// "Artist - Title - VLC media player" → (Title, Artist). Returns null when the player shows no track
    /// (just its own name). File names lose their extension. Pure and unit-tested.
    /// </summary>
    internal static (string Title, string Artist)? ParseTitle(string window, string? suffix, string app)
    {
        var t = window.Trim();
        if (t.Length == 0) return null;
        if (suffix is not null)
        {
            if (!t.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return null;   // idle: "VLC media player"
            t = t[..^suffix.Length].Trim();
        }
        if (t.Length == 0 || t.Equals(app, StringComparison.OrdinalIgnoreCase)) return null;
        // Winamp numbers the playlist entry: "12. Artist - Title"
        var dot = t.IndexOf(". ", StringComparison.Ordinal);
        if (dot is > 0 and < 5 && t[..dot].All(char.IsDigit)) t = t[(dot + 2)..];
        var ext = Path.GetExtension(t);
        if (ext.Length is >= 3 and <= 5 && ext[1..].All(char.IsLetterOrDigit)) t = t[..^ext.Length];
        var sep = t.IndexOf(" - ", StringComparison.Ordinal);
        return sep > 0 ? (t[(sep + 3)..].Trim(), t[..sep].Trim()) : (t, "");
    }

    private void Set(WindowPlayer? p)
    {
        var old = Current;
        if (p is not null && (old is null || old.Hwnd != p.Hwnd || old.Title != p.Title)) _lastSound = DateTime.MinValue;
        // Between two songs in the same VLC, its window is a better guide than a moment of silence.
        var told = p is not null && (p.App == ClassicName || p.Duration > TimeSpan.Zero || p.App == "VLC" && old is { App: "VLC" } && old.Hwnd == p.Hwnd && old.Duration > TimeSpan.Zero);
        Current = p is null ? null : told ? p : p with { Playing = Playing(p) };
        if (Current is null && _wmpPid == 0) _levelTimer.Stop(); else if (!_levelTimer.IsEnabled) _levelTimer.Start();
        WatchVlc();
        Tell();
    }

    private WindowPlayer? _told;
    /// <summary>Say so when something differs from what was last told; many small steps in one direction add up to a change.</summary>
    private void Tell()
    {
        if (Same(_told, Current)) return;
        _told = Current;
        Changed?.Invoke();
    }

    /// <summary>Equal apart from the playhead moving on as expected (a jump — a seek — counts as a change).</summary>
    internal static bool Same(WindowPlayer? a, WindowPlayer? b)
    {
        if (a is null || b is null) return a is null && b is null;
        // The length read from VLC's window settles by fractions of a second.
        if (Math.Abs((a.Duration - b.Duration).TotalSeconds) >= 0.2 || a with { Position = default, At = default, Duration = default } != b with { Position = default, At = default, Duration = default }) return false;
        if (a.Duration <= TimeSpan.Zero) return true;
        var expected = a.Playing ? a.Position + (b.At - a.At) * a.Rate : a.Position;
        return Math.Abs((b.Position - expected).TotalSeconds) < Drift;
    }

    /// <summary>Lyrics follow the playhead word by word, so being this far off (seconds) is worth correcting.</summary>
    private const double Drift = 0.12;

    // ------------------------------------------------------------------ VLC
    private VlcWindow? _vlc;
    private IntPtr _vlcHwnd;
    private string _vlcSong = "";
    private double _vlcSongFrom;
    private bool _shown = true;

    /// <summary>Whether WinOrbit shows this player now, rather than an app with a media session.</summary>
    internal bool Shown { set { _shown = value; TellVlc(); } }

    /// <summary>With the screen off or the PC locked nobody follows the playhead, so VLC's window is read as seldom as for an app that isn't shown.</summary>
    private void TellVlc() { if (_vlc is not null) _vlc.Shown = _shown && IsScreenShowing; }
    private static bool IsScreenShowing => Hub.Power is not { IsScreenShowing: false };
    private void OnScreen() => _ui.BeginInvoke(TellVlc);

    /// <summary>Read VLC's window while it has a song open, and only then.</summary>
    private void WatchVlc()
    {
        if (Current is not { App: "VLC" } now)
        {
            _vlc?.Dispose(); _vlc = null; _vlcHwnd = IntPtr.Zero; _vlcSong = "";
            return;
        }
        if (_vlc is null || _vlcHwnd != now.Hwnd)
        {
            _vlc?.Dispose();
            _vlcHwnd = now.Hwnd;
            _vlcSong = "";
            VlcWindow? mine = null;
            _vlc = mine = new VlcWindow(now.Hwnd, (line, seekable) => _ui.BeginInvoke(() => { if (mine is not null && ReferenceEquals(mine, _vlc)) VlcHeard(line, seekable); })) { Shown = _shown && IsScreenShowing };
        }
        var song = now.Title + "|" + now.Artist;
        if (song == _vlcSong) return;
        _vlcSong = song;
        _vlcSongFrom = VlcWindow.Now;
        _vlc.FileLength = null;
        _vlc.Wake();
        _ = FileLengthAsync(_vlc, now.Title);
    }

    private void VlcHeard(VlcTimeline? line, bool seekable)
    {
        if (Current is not { App: "VLC" } now || line is not null && line.At < _vlcSongFrom) return;   // still the last song's
        if (line is null)
        {
            if (now.Duration > TimeSpan.Zero) { Current = now with { Position = default, At = default, Duration = default, CanSeek = false, Rate = 1 }; Tell(); }
            return;   // playing or paused is told by its sound
        }
        Current = now with
        {
            Position = TimeSpan.FromSeconds(Math.Clamp(line.Position, 0, line.Length)), Duration = TimeSpan.FromSeconds(line.Length), Playing = line.Playing ?? now.Playing, CanSeek = seekable, Rate = line.Rate,
            At = DateTimeOffset.UtcNow - TimeSpan.FromSeconds(VlcWindow.Now - line.At),
        };
        Tell();
    }

    /// <summary>The song's exact length from its file: VLC shows whole seconds, and lyrics are told apart by less.</summary>
    private static async Task FileLengthAsync(VlcWindow vlc, string title)
    {
        try
        {
            if (await Task.Run(() => VlcFile(title)) is not { } path) return;
            var file = await Windows.Storage.StorageFile.GetFileFromPathAsync(path);
            var length = (await file.Properties.GetMusicPropertiesAsync()).Duration;
            if (length > TimeSpan.Zero) vlc.FileLength = length.TotalSeconds;
        }
        catch (Exception ex) { Log.Info("A file's length wasn't available: " + ex.GetType().Name); }
    }

    // ------------------------------------------------------------------ classic Windows Media Player
    private ClassicMediaPlayer? _wmp;
    private int _wmpPid;
    private IntPtr _wmpHwnd;
    private bool _wmpShown;
    private DateTime _wmpSince;
    private DateTime _wmpRetryAt;

    private WindowPlayer? ReadClassic(IntPtr hwnd, int pid)
    {
        if (_wmpPid != pid)
        {
            _wmp?.Dispose(); _wmp = new ClassicMediaPlayer(); _wmpPid = pid; _wmpRetryAt = default;
            _wmpShown = false; _wmpSince = DateTime.UtcNow;
        }
        if (!_levelTimer.IsEnabled) _levelTimer.Start();   // keeps checking while it starts up and while it's open
        if (IsWindowVisible(hwnd) && GetWindowTextLength(hwnd) > 0) _wmpHwnd = hwnd;
        if (!HasVisibleWindow(pid)) return null;            // still starting (or closing): never link to a windowless player
        _wmpShown = true;
        if (_wmp is null) return null;
        if (!_wmp.Connected)
        {
            if (DateTime.UtcNow < _wmpRetryAt) return null;
            _wmpRetryAt = DateTime.UtcNow.AddSeconds(30);   // if the link helper fails, don't keep restarting it
            if (!_wmp.Connect(pid)) return null;
            Log.Info("Linking to classic Windows Media Player");
        }
        if (_wmp.Read() is not { } t) return null;
        return new WindowPlayer(_wmpHwnd != IntPtr.Zero ? _wmpHwnd : hwnd, pid, ClassicName, t.Title, t.Artist, t.Playing)
        {
            Process = "wmplayer", File = t.File, Album = t.Album, Position = t.Position, At = _wmp.ReadAt, Duration = t.Duration, CanSeek = t.Duration > TimeSpan.Zero,
        };
    }

    /// <summary>
    /// The player counts as open while it shows a window. Once the user closes it, the link is released at
    /// once — otherwise our connection would keep wmplayer.exe running invisibly in the background.
    /// </summary>
    private bool ClassicStillOpen()
    {
        if (_wmpPid == 0) return false;
        var alive = false;
        try { using var p = Process.GetProcessById(_wmpPid); alive = !p.HasExited; } catch { /* no such process: it is closed */ }
        if (alive && HasVisibleWindow(_wmpPid)) return true;
        if (alive && !_wmpShown && DateTime.UtcNow - _wmpSince < TimeSpan.FromSeconds(20)) return true;   // window not up yet
        _wmp?.Dispose(); _wmp = null; _wmpPid = 0; _wmpHwnd = IntPtr.Zero;
        return false;
    }

    internal static bool HasVisibleWindow(int pid)
    {
        var found = false;
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h)) return true;
            Native.GetWindowThreadProcessId(h, out var p);
            if ((int)p != pid || GetWindowTextLength(h) == 0) return true;
            found = true;
            return false;
        }, IntPtr.Zero);
        return found;
    }


    public async Task<bool> SeekAsync(TimeSpan position)
    {
        if (Current?.App == "VLC" && _vlc is { } vlc)
        {
            if (!await vlc.SeekAsync(position.TotalSeconds) || Current?.App != "VLC") return false;
            // Shown at once. Where it really landed is in the next reading, which is compared with this.
            _told = Current = Current with { Position = position, At = DateTimeOffset.UtcNow };
            return true;
        }
        if (Current?.App != ClassicName || _wmp is null) return false;
        var ok = _wmp.Seek(position);
        Soon();
        return ok;
    }

    private DispatcherTimer? _soon;
    /// <summary>Re-read shortly after a control so the island reflects it without waiting for the next tick.</summary>
    private void Soon()
    {
        _soon ??= new DispatcherTimer(DispatcherPriority.Background, _ui) { Interval = TimeSpan.FromMilliseconds(350) };
        _soon.Tick -= SoonTick; _soon.Tick += SoonTick;
        _soon.Stop(); _soon.Start();
    }
    private void SoonTick(object? s, EventArgs e) { _soon?.Stop(); CheckLevel(); }

    private bool Playing(WindowPlayer p)
    {
        if (_peak(p.Pid) > 0.0005) _lastSound = DateTime.UtcNow;
        return DateTime.UtcNow - _lastSound < TimeSpan.FromSeconds(2.5);   // brief quiet passages don't count as paused
    }

    private void CheckLevel()
    {
        if (_wmpPid != 0)
        {
            if (!ClassicStillOpen()) { if (Current?.App == ClassicName) ScanAll(); else if (Current is null) _levelTimer.Stop(); return; }
            // Classic Media Player has no change events we can receive here: read it once a second while open.
            if (Current is null || Current.App == ClassicName) { Set(ReadClassic(_wmpHwnd, _wmpPid)); return; }
        }
        if (Current is null) { _levelTimer.Stop(); return; }
        if (Current.Duration > TimeSpan.Zero) return;   // VLC's own window tells
        var playing = Playing(Current);
        if (playing != Current.Playing) { Current = Current with { Playing = playing }; Tell(); }
    }

    // ------------------------------------------------------------------ album art for VLC
    /// <summary>
    /// The file VLC is playing, from its own recent-files list (newest first), matched against the title VLC
    /// shows so a stale entry is never used. Null when it can't be matched.
    /// </summary>
    public static string? VlcFile(string title)
    {
        try
        {
            var ini = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "vlc", "vlc-qt-interface.ini");
            if (!File.Exists(ini)) return null;
            var line = File.ReadLines(ini).SkipWhile(l => l.Trim() != "[RecentsMRL]").Skip(1).FirstOrDefault(l => l.StartsWith("list=", StringComparison.Ordinal));
            if (line is null) return null;
            foreach (var mrl in line[5..].Split(", ").Take(5))
            {
                if (!Uri.TryCreate(mrl.Trim(), UriKind.Absolute, out var uri) || !uri.IsFile) continue;
                var path = uri.LocalPath;
                if (File.Exists(path) && NameMatches(Path.GetFileNameWithoutExtension(path), title)) return path;
            }
        }
        catch { /* VLC is writing its list, or it holds something else: no file, no cover */ }
        return null;
    }

    internal static bool NameMatches(string fileName, string title)
    {
        static string Norm(string s) => new string(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
        var f = Norm(fileName); var t = Norm(title);
        return t.Length >= 3 && f.Contains(t) || t.Length > 0 && t.Contains(f) && f.Length >= 3;
    }

    // ------------------------------------------------------------------ controls
    // Never post WM_APPCOMMAND or keystrokes to these windows: VLC 3.0.23 crashes on a posted WM_APPCOMMAND
    // (reproduced twice). VLC gets the message of its own taskbar buttons (see VlcWindow). For the others the safe route is a
    // real media-key press, but Windows hands media keys to whichever app owns them, so it is only used when it will
    // reach this player.

    /// <summary>
    /// Press a media key for the window player. Returns null when sent, otherwise a short explanation of why
    /// it can't be controlled safely (shown in the island).
    /// </summary>
    public string? Control(byte mediaKey, bool otherSessionExists)
    {
        if (Current is null) return null;
        if (Current.App == ClassicName && _wmp is not null)
        {
            if (mediaKey == Native.VK_MEDIA_PLAY_PAUSE) _wmp.PlayPause();
            else if (mediaKey == Native.VK_MEDIA_NEXT_TRACK) _wmp.Next();
            else if (mediaKey == Native.VK_MEDIA_PREV_TRACK) _wmp.Previous();
            Soon();
            return null;
        }
        if (Current.App == "VLC" && _vlc is { } vlc)
        {
            vlc.Press(mediaKey == Native.VK_MEDIA_NEXT_TRACK ? VlcWindow.Button.Next : mediaKey == Native.VK_MEDIA_PREV_TRACK ? VlcWindow.Button.Previous : VlcWindow.Button.PlayPause);
            return null;
        }
        if (otherSessionExists) return Lang.F($"{Current.App} can't be controlled from outside while another app is also playing media");
        Native.keybd_event(mediaKey, 0, 1, UIntPtr.Zero);
        Native.keybd_event(mediaKey, 0, 3, UIntPtr.Zero);
        _levelTimer.Stop(); _levelTimer.Start();
        return null;
    }

    public void Dispose()
    {
        if (Hub.Power is { } power) power.ScreenChanged -= OnScreen;
        if (_hookName != IntPtr.Zero) Native.UnhookWinEvent(_hookName);
        if (_hookDestroy != IntPtr.Zero) Native.UnhookWinEvent(_hookDestroy);
        if (_hookShow != IntPtr.Zero) Native.UnhookWinEvent(_hookShow);
        _wmp?.Dispose();
        _vlc?.Dispose();
        _levelTimer.Stop();
    }
}
