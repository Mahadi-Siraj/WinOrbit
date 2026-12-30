using System.IO;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;
using WinOrbit.Core;
using WinOrbit.Interop;

namespace WinOrbit.Services;

/// <summary>One Windows notification as the island shows it. Held in memory only.</summary>
public sealed record WinNote(uint Id, string AppId, string App, string Title, string Body, DateTimeOffset At)
{
    public ImageSource? Logo { get; init; }
}

/// <summary>
/// Windows notifications on the island (opt-in). Reads the notifications Windows already shows, through Windows' own
/// notification listener (<c>UserNotificationListener</c>, allowed in Settings › Privacy › Notifications), on this PC.
/// <para>
/// When Windows pushes "the list changed" (<c>NotificationChanged</c>, which Windows offers only to apps installed
/// from a package, such as the Store build) that event says when to look. Otherwise WinOrbit asks Windows for the list
/// every 2 seconds, and reads only what it hasn't read yet (every 10 seconds during Do not disturb, games and presentations,
/// when nothing pops up anyway). Windows' notification database gives no file change notices, so there is no cheaper
/// signal. Asking for the list is dear, so most looks only ask when Windows last wrote its notifications down; nothing is
/// looked at while the screen is off or locked.
/// </para>
/// Nothing is written, logged or sent: notification text lives in memory while Windows still lists the notification.
/// </summary>
public sealed class WinNotifications : IDisposable
{
    private readonly Dispatcher _ui;
    private readonly HashSet<uint> _known = new();
    private Dictionary<(uint, DateTimeOffset), WinNote> _read = new();
    private readonly Dictionary<string, ImageSource?> _logos = new(StringComparer.OrdinalIgnoreCase);
    private DispatcherTimer? _tick;
    internal const int VisibleLimit = 30;
    internal int Session { get; private set; }
    private bool _denied;
    private bool _on, _first = true, _busy, _again, _pushed;
    private (DateTime, long)? _written;
    private int _glances;

    /// <summary>A notification that just arrived and passes the filters (raised on the UI thread).</summary>
    public event Action<WinNote>? Arrived;
    /// <summary>The list changed: one arrived, was dismissed here or in Windows, or the list was cleared (UI thread).</summary>
    public event Action? Changed;

    /// <summary>What Windows lists now, newest first.</summary>
    public IReadOnlyList<WinNote> Current { get; private set; } = Array.Empty<WinNote>();

    public WinNotifications(Dispatcher ui) => _ui = ui;

    /// <summary>Whether Windows lets WinOrbit read notifications (Settings › Privacy &amp; security › Notifications).</summary>
    public static UserNotificationListenerAccessStatus Access => AskAccess() ?? UserNotificationListenerAccessStatus.Denied;

    /// <summary>Null when Windows gives no answer.</summary>
    private static UserNotificationListenerAccessStatus? AskAccess()
    {
        try { return UserNotificationListener.Current.GetAccessStatus(); }
        catch (Exception ex) { Log.WarnOnce("Notification access", ex); return null; }
    }

    /// <summary>Asks Windows for access when it hasn't been decided yet (must run on the UI thread).</summary>
    public static async Task<bool> AskAsync()
    {
        try
        {
            var now = Access;
            if (now == UserNotificationListenerAccessStatus.Allowed) return true;
            if (now == UserNotificationListenerAccessStatus.Denied) return false;
            return await UserNotificationListener.Current.RequestAccessAsync() == UserNotificationListenerAccessStatus.Allowed;
        }
        catch (Exception ex) { Log.Warn("Notifications: can't ask for access: " + ex.Message); return false; }
    }

    public void SetEnabled(bool on)
    {
        if (on == _on) return;
        _on = on;
        ++Session;
        if (!on)
        {
            if (_pushed) { try { UserNotificationListener.Current.NotificationChanged -= OnPushed; } catch { /* access was taken back: nothing comes any more */ } _pushed = false; }
            _tick?.Stop();
            if (Hub.Power is { } was) was.ScreenChanged -= OnScreen;
            _known.Clear(); _logos.Clear(); _read = new();
            _first = true;
            Current = Array.Empty<WinNote>();
            Changed?.Invoke();
            return;
        }
        try { UserNotificationListener.Current.NotificationChanged += OnPushed; _pushed = true; }
        catch { _pushed = false; }   // 0x80070490 outside a package: ask every few seconds instead
        _tick ??= new DispatcherTimer(DispatcherPriority.Background, _ui);
        _tick.Tick -= OnTick;
        _tick.Tick += OnTick;
        _tick.Interval = PollEvery(_pushed, false);
        _tick.Start();
        if (Hub.Power is { } power) { power.ScreenChanged -= OnScreen; power.ScreenChanged += OnScreen; }
        _ = SyncAsync();
    }

    /// <summary>Nobody sees a card on a dark or locked screen. What came meanwhile is read when it is back.</summary>
    private void OnScreen() => _ui.BeginInvoke(() =>
    {
        if (!_on || _tick is null || _tick.IsEnabled != Pace.Dark) return;
        if (Pace.Dark) { _tick.Stop(); return; }
        _tick.Start();
        _ = SyncAsync();
    });

    private void OnPushed(UserNotificationListener sender, UserNotificationChangedEventArgs e) => _ui.BeginInvoke(() => { if (_on) _ = SyncAsync(); });

    private void OnTick(object? sender, EventArgs e)
    {
        if (!_on || _tick is null) return;
        var quiet = Quiet();
        _tick.Interval = PollEvery(_pushed, quiet);
        _ = SyncAsync(glance: true);
    }

    /// <summary>How often to ask Windows: rarely when it pushes changes, every 2 s otherwise, every 10 s while quiet.</summary>
    internal static TimeSpan PollEvery(bool pushed, bool quiet) => TimeSpan.FromSeconds(pushed ? 60 : quiet ? 10 : 2);

    /// <summary>Look now (after a dismissal, say).</summary>
    public void Refresh() { if (_on) _ = SyncAsync(); }

    private bool CanRead(int session)
    {
        if (!_on || Session != session) return false;
        if (AskAccess() is not { } access) return false;   // no answer is not a no: look again next time
        if (access == UserNotificationListenerAccessStatus.Allowed) { _denied = false; return true; }
        if (!_denied)
        {
            _denied = true;
            ++Session;
            _known.Clear();
            _logos.Clear();
            _read = new();
            _first = true;
            Current = Array.Empty<WinNote>();
            Changed?.Invoke();
        }
        return false;
    }

    /// <summary>
    /// Whether to ask Windows for the list, which takes it about 30 ms and hundreds of wake-ups: when its notifications were
    /// written since, or that can't be seen, and otherwise every fifth look, to be sure.
    /// </summary>
    internal static bool LookCloser((DateTime, long)? before, (DateTime, long)? now, int glances) => now is null || before != now || glances >= Sure;
    private const int Sure = 4;

    /// <summary>When Windows last wrote to where it keeps notifications, and how long that file is. Nothing in it is read.</summary>
    private static (DateTime, long)? Written()
    {
        try
        {
            using var file = File.OpenHandle(Store, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return (File.GetLastWriteTimeUtc(file), RandomAccess.GetLength(file));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }   // then the list itself is asked for, as before
    }

    private static readonly string Store = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Notifications\wpndatabase.db-wal");

    private async Task SyncAsync(bool glance = false)
    {
        if (_busy) { _again |= !glance; return; }
        _busy = true;
        try
        {
            do
            {
                _again = false;
                var session = Session;
                if (!CanRead(session)) return;
                var written = Written();
                if (glance && !LookCloser(_written, written, _glances)) { _glances++; return; }
                // Windows may write a moment before the new one is in the list, so the look after a change is a close one too.
                (_glances, _written) = (written != _written ? Sure : 0, written);
                glance = false;   // looking again means that something happened meanwhile
                var had = _read;
                var now = await Task.Run(async () =>
                {
                    var raw = await UserNotificationListener.Current.GetNotificationsAsync(NotificationKinds.Toast);
                    return ReadNew(raw.Select(n => (n.Id, n.CreationTime, n)), had, Read);
                });
                if (!CanRead(session)) continue;
                _read = now;
                var list = now.Values.OrderByDescending(n => n.At).ToList();
                var withLogos = new List<WinNote>(list.Count);
                foreach (var n in list)
                {
                    if (session != Session) break;
                    withLogos.Add(n with { Logo = await LogoAsync(n, session) });
                }
                if (!CanRead(session)) continue;
                var fresh = Fresh(list.Select(n => (n.Id, n.At)), _known, DateTimeOffset.Now, _first);
                var changed = _first || list.Count != Current.Count || list.Zip(Current).Any(p => !SameNotification(p.First, p.Second));
                _known.Clear();
                foreach (var n in list) _known.Add(n.Id);
                _first = false;
                Current = withLogos;
                if (changed) Changed?.Invoke();
                foreach (var id in fresh)
                {
                    if (Session != session) break;
                    var n = withLogos.First(x => x.Id == id);
                    if (ShouldShow(n.App, n.AppId, Hub.Settings.Island.NotificationMuted, Quiet())) Arrived?.Invoke(n);
                }
            } while (_again && _on);
        }
        catch (Exception ex) { Log.Warn("Notifications: " + ex.GetType().Name); }
        finally { _busy = false; }
    }

    internal const int ReadAgain = 3;

    /// <summary>
    /// What is listed now. Asking Windows for one notification's words takes milliseconds, and someone who never clears
    /// the list has hundreds, so each is read once. The newest few are read every time: an app may still change those.
    /// </summary>
    internal static Dictionary<(uint, DateTimeOffset), WinNote> ReadNew<T>(IEnumerable<(uint Id, DateTimeOffset At, T Raw)> listed, IReadOnlyDictionary<(uint, DateTimeOffset), WinNote> had, Func<T, WinNote?> read)
    {
        var now = new Dictionary<(uint, DateTimeOffset), WinNote>();
        foreach (var (n, i) in listed.OrderByDescending(n => n.At).Select((n, i) => (n, i)))
            if (((i >= ReadAgain ? had.GetValueOrDefault((n.Id, n.At)) : null) ?? read(n.Raw)) is { } note) now[(n.Id, n.At)] = note;
        return now;
    }

    private static WinNote? Read(UserNotification n)
    {
        try
        {
            var binding = n.Notification?.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric);
            var texts = binding?.GetTextElements().Select(t => t.Text).ToList() ?? new List<string>();
            var (title, body) = Texts(texts);
            string app = "", id = "";
            try { app = n.AppInfo?.DisplayInfo?.DisplayName ?? ""; id = n.AppInfo?.AppUserModelId ?? ""; } catch { /* the app was removed */ }
            if (title.Length == 0 && body.Length == 0) return null;
            return new WinNote(n.Id, id, app.Length > 0 ? app : Lang.T("An app"), title, body, n.CreationTime);
        }
        catch (Exception ex) { Log.WarnOnce("Reading a notification", ex); return null; }
    }

    private async Task<ImageSource?> LogoAsync(WinNote n, int session)
    {
        var key = n.AppId.Length > 0 ? n.AppId : n.App;
        if (_logos.TryGetValue(key, out var cached)) return cached;
        ImageSource? logo = null;
        try
        {
            var info = UserNotificationListener.Current.GetNotification(n.Id)?.AppInfo?.DisplayInfo;
            if (info is not null)
            {
                using var raw = await info.GetLogo(new Windows.Foundation.Size(64, 64)).OpenReadAsync();
                using var stream = raw.AsStreamForRead();
                var copy = new MemoryStream();
                await stream.CopyToAsync(copy);
                copy.Position = 0;
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 64;
                bmp.StreamSource = copy;
                bmp.EndInit();
                bmp.Freeze();
                logo = bmp;
            }
        }
        catch { /* no logo: the card is drawn without */ }
        if (Session == session) _logos[key] = logo;
        return logo;
    }

    /// <summary>What the card says: the sender or subject, then the app and the message (or just the app when text is hidden).</summary>
    internal static (string Title, string Sub) CardTexts(WinNote n, bool showText, int count = 1)
    {
        var news = count > 1 ? Lang.F($"{count} new") : "";
        if (!showText) return (n.App, count > 1 ? Lang.F($"{count} new notifications") : Lang.T("New notification"));
        return (n.Title, string.Join(" · ", new[] { n.App, news, n.Body }.Where(t => t.Length > 0)));
    }

    /// <summary>The same app about the same thing (a chat, a build): they share one card. With the text hidden, the same app is enough.</summary>
    internal static bool Belong(WinNote a, WinNote b, bool showText) =>
        a.AppId == b.AppId && a.App == b.App && (!showText || a.Title == b.Title);

    /// <summary>A new notification joins the ones on show if it belongs to them, else it starts afresh. Newest first; one that an app sent again counts once.</summary>
    internal static List<WinNote> Join(IReadOnlyList<WinNote> showing, WinNote n, bool showText) =>
        showing.Count > 0 && Belong(showing[0], n, showText)
            ? [.. showing.Where(o => o.Id != n.Id).Append(n).OrderByDescending(o => o.At)]
            : [n];

    /// <summary>The list (newest first) with everything that belongs together in one pile, at the place of its newest.</summary>
    internal static List<List<WinNote>> Piles(IEnumerable<WinNote> notes, bool showText)
    {
        var piles = new List<List<WinNote>>();
        foreach (var n in notes)
            if (piles.Find(p => Belong(p[0], n, showText)) is { } pile) pile.Add(n);
            else piles.Add([n]);
        return piles;
    }

    /// <summary>What a pile's row says: its newest three messages, the same words once.</summary>
    internal static string[] Lines(IEnumerable<WinNote> pile) => [.. pile.Select(n => n.Body).Where(b => b.Length > 0).Distinct().Take(3)];

    internal static bool SameNotification(WinNote a, WinNote b) =>
        a.Id == b.Id && a.At == b.At && a.AppId == b.AppId && a.App == b.App && a.Title == b.Title && a.Body == b.Body;

    /// <summary>
    /// Dismisses the notifications the user confirmed, off the UI thread because there can be hundreds. Stops if
    /// notifications are switched off meanwhile. Returns how many Windows would not dismiss.
    /// </summary>
    internal async Task<int> DismissAllAsync(IReadOnlyList<WinNote> confirmed, int session)
    {
        if (!CanRead(session)) return 0;
        var failed = await Task.Run(() => DismissMatching(confirmed, Lookup, Remove, () => Session == session));
        Refresh();
        return failed;
    }

    private static WinNote? Lookup(uint id) => UserNotificationListener.Current.GetNotification(id) is { } raw ? Read(raw) : null;
    private static void Remove(uint id) => UserNotificationListener.Current.RemoveNotification(id);

    /// <summary>
    /// Dismisses exactly the notifications in <paramref name="confirmed"/>, and each only while Windows still holds the
    /// very same one under its id: a changed, replaced or newer notification stays.
    /// </summary>
    internal static int DismissMatching(IEnumerable<WinNote> confirmed, Func<uint, WinNote?> lookup, Action<uint> dismiss, Func<bool>? go = null)
    {
        var failed = 0;
        foreach (var original in confirmed)
        {
            if (go?.Invoke() == false) break;
            try
            {
                if (lookup(original.Id) is { } current && SameNotification(original, current))
                    dismiss(original.Id);
            }
            catch (Exception ex) { ++failed; Log.WarnOnce("Dismissing a notification", ex); }
        }
        return failed;
    }

    /// <summary>Opens the app a notification came from (through its app id, the way Start opens it).</summary>
    public static void Open(WinNote n)
    {
        if (!OpensByAppId(n.AppId)) return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "\"shell:AppsFolder\\" + n.AppId + "\"") { UseShellExecute = false }); }
        catch (Exception ex) { Log.Warn("Notifications: can't open the app: " + ex.Message); }
    }

    /// <summary>Windows' own "don't disturb" states: Do not disturb, a fullscreen game, a presentation, busy.</summary>
    internal static bool Quiet()
    {
        try { return Native.SHQueryUserNotificationState(out var state) == 0 && IsQuiet(state) || Toasts.Mode() > 0; }
        catch (Exception ex) { Log.WarnOnce("Reading Do not disturb", ex); return false; }
    }

    // ----- decisions (tested) -----

    /// <summary>
    /// QUERY_USER_NOTIFICATION_STATE values that mean "not now": 1 not present (locked, screen saver), 2 busy
    /// (fullscreen app), 3 a fullscreen Direct3D game, 4 presentation mode, 6 the quiet hour after a new Windows. Do not disturb isn't among them; Toasts.Mode knows it.
    /// 5 accepts notifications and 7 is a Windows Store app running fullscreen-ish but still accepting them.
    /// </summary>
    internal static bool IsQuiet(int state) => state is 1 or 2 or 3 or 4 or 6;

    /// <summary>
    /// The ids that are new since the last look. The very first look only learns what is there (nothing old pops
    /// up when you turn it on or start WinOrbit), and anything older than a minute is not news.
    /// </summary>
    internal static List<uint> Fresh(IEnumerable<(uint Id, DateTimeOffset At)> now, IReadOnlySet<uint> known, DateTimeOffset clock, bool first)
    {
        if (first) return new List<uint>();
        return now.Where(n => !known.Contains(n.Id) && clock - n.At < TimeSpan.FromMinutes(1)).OrderBy(n => n.At).Select(n => n.Id).ToList();
    }

    /// <summary>
    /// A toast's text lines as a title and a body: the first line is the title (often the sender), the rest is the
    /// message, joined into one line. Control characters go, runs of spaces become one, and both are kept short.
    /// </summary>
    internal static (string Title, string Body) Texts(IReadOnlyList<string> lines)
    {
        var clean = lines.Select(Clean).Where(s => s.Length > 0).ToList();
        if (clean.Count == 0) return ("", "");
        var title = Cap(clean[0], 120);
        var body = Cap(string.Join(" · ", clean.Skip(1)), 400);
        return (title, body);
    }

    internal static string Clean(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new StringBuilder(s.Length);
        var space = false;
        foreach (var ch in s)
        {
            if (char.IsWhiteSpace(ch) || char.IsControl(ch)) { space = sb.Length > 0; continue; }
            if (space) { sb.Append(' '); space = false; }
            sb.Append(ch);
        }
        return sb.ToString();
    }

    private static string Cap(string s, int max) => s.Length <= max ? s : s[..(max - 1)].TrimEnd() + "…";

    /// <summary>Whether this notification pops up on the island: not muted, not WinOrbit's own, not while Windows says quiet.</summary>
    internal static bool ShouldShow(string app, string appId, IEnumerable<string> muted, bool quiet)
    {
        if (quiet) return false;
        if (app.Contains("WinOrbit", StringComparison.OrdinalIgnoreCase) || appId.Contains("WinOrbit", StringComparison.OrdinalIgnoreCase)) return false;
        return !muted.Any(m => m.Equals(app, StringComparison.OrdinalIgnoreCase) || (appId.Length > 0 && m.Equals(appId, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Only a plain app id goes to <c>shell:AppsFolder</c> (no paths, switches or quotes).</summary>
    internal static bool OpensByAppId(string appId) =>
        appId.Length is > 0 and < 260 && appId.All(c => char.IsLetterOrDigit(c) || c is '.' or '_' or '-' or '!' or '{' or '}' or '\\' or ' ')
        && !appId.Contains("..", StringComparison.Ordinal) && !appId.StartsWith('\\');

    /// <summary>What "Clear all…" asks, with the exact number, including the ones the tab has no room for.</summary>
    internal static (string Title, string Message) ClearQuestion(int count) =>
        (count == 1 ? Lang.T("Clear 1 notification?") : Lang.F($"Clear all {count} notifications?"),
            Lang.F($"{(count == 1 ? Lang.T("This removes it from Windows Notification Center too.")
                : Lang.F($"This removes all {count} from Windows Notification Center too{(count > VisibleLimit ? Lang.F($", including {count - VisibleLimit} older ones not shown here.") : ".")}"))} Notifications that arrive or change after this will stay."));

    /// <summary>"now", "4 min", "2 h", "Mon".</summary>
    internal static string When(DateTimeOffset at, DateTimeOffset now)
    {
        var t = now - at;
        if (t < TimeSpan.FromMinutes(1)) return Lang.T("now");
        if (t < TimeSpan.FromHours(1)) return Lang.F($"{(int)t.TotalMinutes} min");
        if (t < TimeSpan.FromHours(24)) return $"{(int)t.TotalHours} h";
        return at.LocalDateTime.ToString("ddd");
    }

    public void Dispose() => SetEnabled(false);
}
