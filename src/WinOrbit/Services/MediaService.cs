using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Interop;
using Windows.Media.Control;

namespace WinOrbit.Services;

/// <summary>
/// Now-playing information and transport control through the Windows media session API
/// (the same source the Windows volume flyout uses). Purely event driven and entirely local.
/// </summary>
public sealed class MediaService : IPlayer
{
    public bool HasSession { get; private set; }
    public string Title { get; private set; } = "";
    public string Artist { get; private set; } = "";
    public string Album { get; private set; } = "";
    public string Source { get; private set; } = "";
    public bool IsPlaying { get; private set; }
    public ImageSource? Art { get; private set; }
    public TimeSpan Duration { get; private set; }
    /// <summary>Shuffle is on in the player; null when the player doesn't say.</summary>
    public bool? Shuffle { get; private set; }
    /// <summary>The player's repeat mode; null when the player doesn't say.</summary>
    public MediaRepeat? Repeat { get; private set; }
    /// <summary>The player lets other apps turn shuffle on and off.</summary>
    public bool CanShuffle { get; private set; }
    /// <summary>The player lets other apps change its repeat mode.</summary>
    public bool CanRepeat { get; private set; }
    /// <summary>The app you chose to follow (its app id), or null to follow whichever is playing.</summary>
    public string? Pinned { get; private set; }
    /// <summary>Something is playing or paused with known details — what the UI should treat as "a track".</summary>
    public bool HasTrack => HasSession && (!string.IsNullOrWhiteSpace(Title) || IsPlaying);
    /// <summary>The title, or a sensible stand-in for players that publish none.</summary>
    public string DisplayTitle => !string.IsNullOrWhiteSpace(Title) ? Title : string.IsNullOrWhiteSpace(Source) ? Lang.T("Unknown track") : Lang.F($"Playing in {Source}");

    /// <summary>Any property changed.</summary>
    public event Action? Changed;
    /// <summary>A different track started.</summary>
    public event Action? TrackChanged;

    private readonly Dispatcher _ui;
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private Playhead _head = new(default, default, 1, false);
    /// <summary>The last report <see cref="_head"/> was taken from, and which app's it was.</summary>
    private Playhead.Report? _report;
    private string? _reporter;
    private string _trackKey = "";
    // Bumped only by refreshes that write the track details (title, artist, cover), so a pending fetch of
    // those details is dropped when newer details arrive, but not by the timeline and play/pause updates
    // that keep coming while the cover is still loading.
    private int _detailsVersion;

    public MediaService(Dispatcher ui) => _ui = ui;

    /// <summary>How fast the song moves: 0 while a browser waits for more of it, although it says it is playing.</summary>
    public double Rate => _head.Rate;

    public TimeSpan Position
    {
        get
        {
            var p = _head.Now(DateTimeOffset.UtcNow);
            return Duration > TimeSpan.Zero && p > Duration ? Duration : p;
        }
    }

    private WindowPlayers? _players;
    /// <summary>The current track comes from a player's window title (e.g. classic VLC), so there may be no timeline, and the cover comes from the file.</summary>
    private bool _usingWindow;
    private int _coverTries;

    public async void Start()
    {
        try
        {
            _players = new WindowPlayers(_ui, pid => Hub.Audio?.ProcessPeak(pid) ?? 0);
            _players.Changed += () => _ = RefreshAsync(true);
            _players.Start();
        }
        catch (Exception ex) { Log.Warn("Window-title players unavailable: " + ex.Message); }
        try
        {
            _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            _manager.CurrentSessionChanged += (_, _) => _ui.BeginInvoke(Rebind);
            _manager.SessionsChanged += (_, _) => _ui.BeginInvoke(Rebind);
            Rebind();
        }
        catch (Exception ex) { Log.Warn("Media session API unavailable: " + ex.Message); }
    }

    // Windows' "current" session is often not the one playing (a paused browser tab can hold it while
    // Media Player plays), so every session is watched and the island follows whichever is playing.
    private List<GlobalSystemMediaTransportControlsSession> _all = new();

    private void Rebind()
    {
        try
        {
            foreach (var s in _all)
            {
                s.MediaPropertiesChanged -= OnProps;
                s.PlaybackInfoChanged -= OnPlayback;
                s.TimelinePropertiesChanged -= OnTimeline;
            }
            _all = _manager?.GetSessions().ToList() ?? new();
            foreach (var s in _all)
            {
                s.MediaPropertiesChanged += OnProps;
                s.PlaybackInfoChanged += OnPlayback;
                s.TimelinePropertiesChanged += OnTimeline;
            }
            Choose(true);
        }
        catch (Exception ex) { Log.Error("Media sessions", ex); }
    }

    /// <summary>When a position was reported. A player that never reports one gives the year 1601: then there is nothing to count on from.</summary>
    internal static DateTimeOffset Reported(DateTimeOffset time) => time.Year < 2000 ? default : time;

    private static bool SessionPlaying(GlobalSystemMediaTransportControlsSession s)
    {
        try { return s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; }
        catch { return false; }
    }

    /// <summary>Follow the app you chose; otherwise the playing session (Windows' current one if it plays), else stay, else current.</summary>
    private void Choose(bool forceRefresh)
    {
        GlobalSystemMediaTransportControlsSession? current = null;
        try { current = _manager?.GetCurrentSession(); } catch { /* that player just closed: the list below decides */ }
        if (current is not null && IsHidden(FriendlySource(current.SourceAppUserModelId))) current = null;
        var open = _all.Where(s => !IsHidden(FriendlySource(s.SourceAppUserModelId))).ToList();
        if (Pinned is not null && !open.Any(s => s.SourceAppUserModelId == Pinned)) Pinned = null;   // that app closed
        var list = open.Select(s => (s.SourceAppUserModelId ?? "", SessionPlaying(s))).ToList();
        var i = PickSession(list, current?.SourceAppUserModelId, _session?.SourceAppUserModelId, Pinned);
        i = SameApp(list, i, open.FindIndex(s => ReferenceEquals(s, _session)));
        var best = i >= 0 ? open[i] : current;
        var changed = !ReferenceEquals(best, _session);   // two windows of one app are two sessions with the same id
        _session = best;
        _ = RefreshAsync(changed || forceRefresh);
    }

    /// <summary>
    /// Which session to show: the one you pinned while it's open; else Windows' current session if it plays (a paused
    /// browser tab can hold "current" while Media Player plays), else any that plays, else the one already shown,
    /// else Windows' current one, else the first. -1 when there are none.
    /// </summary>
    internal static int PickSession(IReadOnlyList<(string Id, bool Playing)> sessions, string? currentId, string? shownId, string? pinnedId)
    {
        int Find(string? id) { if (id is null) return -1; for (var i = 0; i < sessions.Count; i++) if (sessions[i].Id == id) return i; return -1; }
        if (pinnedId is not null) for (var i = 0; i < sessions.Count; i++) if (sessions[i].Id == pinnedId && sessions[i].Playing) return i;   // two windows of one app: the one that plays
        if (Find(pinnedId) is >= 0 and var pinned) return pinned;
        var cur = Find(currentId);
        if (cur >= 0 && sessions[cur].Playing) return cur;
        for (var i = 0; i < sessions.Count; i++) if (sessions[i].Playing) return i;
        if (Find(shownId) is >= 0 and var shown) return shown;
        if (cur >= 0) return cur;
        return sessions.Count > 0 ? 0 : -1;
    }

    /// <summary>
    /// An id is all <see cref="PickSession"/> has, so of two windows of one app it takes the first. With neither playing,
    /// the one being shown stays.
    /// </summary>
    internal static int SameApp(IReadOnlyList<(string Id, bool Playing)> sessions, int picked, int shown) =>
        picked >= 0 && shown >= 0 && !sessions[picked].Playing && sessions[shown].Id == sessions[picked].Id ? shown : picked;

    /// <summary>A hidden app's name as it is saved: the one name that is translated is kept in English.</summary>
    internal static string Saved(string name) => name.Equals(Lang.T("Media Player"), StringComparison.OrdinalIgnoreCase) ? "Media Player" : name;

    /// <summary>Whether two names mean the same app. A translated name saved by an earlier version still counts.</summary>
    internal static bool SameName(string a, string b) => Saved(a).Equals(Saved(b), StringComparison.OrdinalIgnoreCase);

    internal static bool IsHidden(string name) => Hub.Settings.Island.HiddenPlayers.Any(n => SameName(n, name));

    /// <summary>Leave an app out of everything WinOrbit shows about music, or bring it back. "Pause everything" still pauses it.</summary>
    internal void Hide(string name, bool hide)
    {
        if (name.Length == 0) return;
        var hidden = Hub.Settings.Island.HiddenPlayers;
        hidden.RemoveAll(n => SameName(n, name));
        if (hide) hidden.Add(Saved(name));
        Hub.Store.Save();
        Choose(true);
    }

    /// <summary>A hidden app that is open right now, so an empty music tab can say why it is empty.</summary>
    internal string? HiddenAndOpen => _all.Select(s => FriendlySource(s.SourceAppUserModelId)).Append(_players?.Current?.App ?? "").FirstOrDefault(n => n.Length > 0 && IsHidden(n));

    /// <summary>Follow this app (an id from <see cref="PlayersAsync"/>), or every app again with null.</summary>
    public void Follow(string? appId)
    {
        Pinned = appId;
        Choose(true);
    }

    /// <summary>Every app with a media session: name, what it's playing, whether it plays, and which one is shown.</summary>
    public async Task<List<MediaPlayerInfo>> PlayersAsync()
    {
        var list = new List<MediaPlayerInfo>();
        foreach (var s in _all.ToList())
        {
            var id = s.SourceAppUserModelId ?? "";
            if (IsHidden(FriendlySource(id))) continue;
            if (list.Any(p => p.Id == id)) continue;   // several tabs of one browser: one entry
            string title = "", artist = "";
            try
            {
                var props = await s.TryGetMediaPropertiesAsync();
                title = props?.Title ?? ""; artist = props?.Artist ?? "";
            }
            catch { /* a player that doesn't answer is listed by its name */ }
            list.Add(new MediaPlayerInfo(id, FriendlySource(id), title, artist, SessionPlaying(s), _session is not null && id == _session.SourceAppUserModelId && !_usingWindow));
        }
        return list;
    }

    private bool IsCurrent(GlobalSystemMediaTransportControlsSession s) => _session is not null && s.SourceAppUserModelId == _session.SourceAppUserModelId;

    private void OnProps(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs e) => _ui.BeginInvoke(() => { if (IsCurrent(s)) _ = RefreshAsync(true); else Choose(false); });
    private void OnPlayback(GlobalSystemMediaTransportControlsSession s, PlaybackInfoChangedEventArgs e) => _ui.BeginInvoke(() => Choose(false));
    private void OnTimeline(GlobalSystemMediaTransportControlsSession s, TimelinePropertiesChangedEventArgs e) => _ui.BeginInvoke(() => { if (IsCurrent(s)) _ = RefreshAsync(false); });

    private const int SmallCover = 256, LargeCover = 800;
    private byte[]? _picture;
    private ImageSource? _large;

    private DispatcherTimer? _bare;
    private string? _madeFor;

    /// <summary>A song without a cover gets a drawn one, but only after a while: many players send theirs a moment after the name.</summary>
    private void SetArt(ImageSource? art, ImageSource? large = null, byte[]? picture = null)
    {
        _bare?.Stop();
        if (art is null && Title.Length > 0)
        {
            if (_madeFor == Title + "|" + Artist) { if (!_made) Make(); return; }   // told again about the same song
            if (_bare is null)
            {
                _bare = new DispatcherTimer(DispatcherPriority.Background, _ui) { Interval = TimeSpan.FromSeconds(2) };
                _bare.Tick += (_, _) => { _bare.Stop(); if (Art is null && Title.Length > 0) { Make(); Changed?.Invoke(); } };
            }
            _bare.Start();
        }
        (Art, _large, _picture, _made) = (art, large, picture, false);
    }

    /// <summary>The cover on show was drawn here (<see cref="Design.MadeCover"/>); the song has none.</summary>
    private bool _made;

    private void Make()
    {
        _madeFor = Title + "|" + Artist;
        (Art, _large, _picture, _made) = (Design.MadeCover.Draw(Title, Artist, SmallCover), null, null, true);
    }

    /// <summary>The cover for Music Mode's big one, read only when that asks for it.</summary>
    public ImageSource? LargeArt
    {
        get
        {
            if (_made) return _large ??= Design.MadeCover.Draw(Title, Artist, LargeCover);
            if (_large is not null || _picture is not { } picture) return _large ?? Art;
            _picture = null;
            try { return _large = Cover(picture, LargeCover); }
            catch (Exception ex) { Log.WarnOnce("Reading a large cover", ex); return Art; }
        }
    }

    /// <summary>A picture whose shorter side is at most <paramref name="pixels"/> (a video's is cut to a square), never made larger.</summary>
    internal static BitmapSource Cover(byte[] bytes, int pixels)
    {
        using var picture = new MemoryStream(bytes);
        var size = BitmapDecoder.Create(picture, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
        var wide = size.PixelWidth >= size.PixelHeight;
        var fits = Math.Min(size.PixelWidth, size.PixelHeight) <= pixels;
        picture.Position = 0;
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        if (!fits && wide) bmp.DecodePixelHeight = pixels;
        else if (!fits) bmp.DecodePixelWidth = pixels;
        bmp.StreamSource = picture;
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    private string? _coverFor;

    /// <summary>Reads the cover of the file a window player has open. Away from the screen's thread: the file may be on a sleeping drive.</summary>
    private async Task FindCoverAsync(WindowPlayer wp)
    {
        string title = wp.Title, artist = wp.Artist;
        _coverFor = title;
        try
        {
            var file = wp.File ?? (wp.App == "VLC" ? await Task.Run(() => WindowPlayers.VlcFile(title)) : null);
            if (file is null || await Launcher.AppIcons.ThumbnailAsync(file) is not { } art) return;
            var large = await Launcher.AppIcons.ThumbnailAsync(file, LargeCover);
            if (!_usingWindow || Title != title || Artist != artist) return;   // the next song is on
            SetArt(art, large);
            Changed?.Invoke();
        }
        catch (Exception ex) { Log.WarnOnce("Reading a player's cover", ex); }
        finally { if (_coverFor == title) _coverFor = null; }
    }

    private async Task RefreshAsync(bool properties)
    {
        var session = _session;
        try
        {
            if (UseWindowPlayer(session, out var wp))
            {
                ++_detailsVersion;
                var wasWindow = _usingWindow;
                _usingWindow = true;
                _players!.Shown = true;
                var sameTrack = Title == wp.Title && Artist == wp.Artist && wasWindow;
                Title = wp.Title; Artist = wp.Artist; Album = wp.Album; Source = wp.App; IsPlaying = wp.Playing;
                Shuffle = null; Repeat = null; CanShuffle = CanRepeat = false;
                // These players don't share artwork; take the embedded cover from the file being played (what Explorer shows).
                // The file may be known a little late, so a missing cover is looked for a few times.
                if (!sameTrack) { _coverTries = 0; SetArt(null); }
                if ((Art is null || _made) && _coverFor != wp.Title && _coverTries++ < 5) _ = FindCoverAsync(wp);
                Duration = wp.Duration;
                _head = new(wp.Position, wp.Duration > TimeSpan.Zero ? wp.At : default, Playhead.Sane(wp.Rate), wp.Playing);
                _report = null;
                HasSession = true;
                var wkey = Title + "|" + Artist;
                var wNew = wkey != _trackKey;
                _trackKey = wkey;
                Changed?.Invoke();
                if (wNew || !wasWindow) TrackChanged?.Invoke();
                return;
            }
            if (_players is not null) _players.Shown = false;
            if (_usingWindow) { _usingWindow = false; properties = true; }   // back to the media session: fetch its details

            if (session is null)
            {
                ++_detailsVersion;
                _head = _head with { Playing = false }; _report = null;
                HasSession = false; IsPlaying = false; Title = Artist = Album = Source = ""; SetArt(null); _trackKey = "";
                Shuffle = null; Repeat = null; CanShuffle = CanRepeat = false;
                Changed?.Invoke();
                return;
            }

            var info = session.GetPlaybackInfo();
            IsPlaying = info?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            var rate = Playhead.Sane(info?.PlaybackRate);
            Shuffle = info?.IsShuffleActive;
            Repeat = info?.AutoRepeatMode is { } mode ? (MediaRepeat)(int)mode : null;
            CanShuffle = info?.Controls?.IsShuffleEnabled == true;
            CanRepeat = info?.Controls?.IsRepeatEnabled == true;
            var tl = session.GetTimelineProperties();
            if (tl is not null)
            {
                Duration = tl.EndTime - tl.StartTime;
                var report = new Playhead.Report(tl.Position, Reported(tl.LastUpdatedTime));
                _head = _head.Next(_reporter == session.SourceAppUserModelId ? _report : null, report, rate, IsPlaying, DateTimeOffset.UtcNow);
                (_report, _reporter) = (report, session.SourceAppUserModelId);
            }
            else _head = _head with { Rate = rate, Playing = IsPlaying };
            Source = FriendlySource(session.SourceAppUserModelId);

            if (properties)
            {
                var version = ++_detailsVersion;
                var props = await session.TryGetMediaPropertiesAsync();
                if (version != _detailsVersion) return;
                Title = props?.Title ?? "";
                Artist = props?.Artist ?? "";
                Album = props?.AlbumTitle ?? "";
                ImageSource? art = null;
                byte[]? picture = null;
                if (props?.Thumbnail is { } thumb)
                {
                    try
                    {
                        using var ras = await thumb.OpenReadAsync();
                        using var stream = ras.AsStreamForRead();
                        var ms = new MemoryStream();
                        await stream.CopyToAsync(ms);
                        picture = ms.ToArray();
                        art = Cover(picture, SmallCover);
                    }
                    catch { art = null; picture = null; }
                }
                if (version != _detailsVersion) return;
                SetArt(art, picture: picture);
            }

            HasSession = !string.IsNullOrWhiteSpace(Title) || IsPlaying;
            var key = Title + "|" + Artist;
            var newTrack = key != _trackKey && !string.IsNullOrWhiteSpace(Title);
            _trackKey = key;
            Changed?.Invoke();
            if (newTrack) TrackChanged?.Invoke();
        }
        catch (Exception ex) { Log.Warn("Media refresh: " + ex.Message); }
    }

    /// <summary>
    /// Prefer the Windows media session (richer: art, timeline). Use a window-title player when there is no
    /// session, or when that player is the one making sound while another app's session is paused.
    /// </summary>
    private bool UseWindowPlayer(GlobalSystemMediaTransportControlsSession? session, out WindowPlayer wp)
    {
        wp = _players?.Current!;
        if (wp is null || IsHidden(wp.App)) return false;
        if (session is null) return true;
        try
        {
            var playing = session.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            return PrefersWindow(wp, session.SourceAppUserModelId, playing, Pinned is not null);
        }
        catch { return true; }
    }

    /// <summary>Whether a player's window says more than the media session. Never over an app you picked.</summary>
    internal static bool PrefersWindow(WindowPlayer window, string? sessionId, bool sessionPlaying, bool pinned) =>
        window.Playing && !sessionPlaying && !pinned
        // The same program: its session knows of a pause at once, its window only seconds after the last sound.
        && !window.Process.Equals(Path.GetFileNameWithoutExtension(sessionId), StringComparison.OrdinalIgnoreCase);

    private static string FriendlySource(string? id)
    {
        if (string.IsNullOrEmpty(id)) return "";
        var s = id;
        var bang = s.IndexOf('!');
        if (bang > 0) s = s[..bang];
        s = Path.GetFileNameWithoutExtension(s);
        if (s.Contains("Spotify", StringComparison.OrdinalIgnoreCase)) return "Spotify";
        if (s.Contains("ZuneMusic", StringComparison.OrdinalIgnoreCase) || s.Contains("ZuneVideo", StringComparison.OrdinalIgnoreCase)) return Lang.T("Media Player");
        if (s.Contains("vlc", StringComparison.OrdinalIgnoreCase)) return "VLC";
        if (s.Contains("brave", StringComparison.OrdinalIgnoreCase)) return "Brave";
        if (s.Contains("chrome", StringComparison.OrdinalIgnoreCase)) return "Chrome";
        if (s.Contains("msedge", StringComparison.OrdinalIgnoreCase) || s.Contains("MicrosoftEdge", StringComparison.OrdinalIgnoreCase)) return "Edge";
        if (s.Contains("firefox", StringComparison.OrdinalIgnoreCase)) return "Firefox";
        var dot = s.LastIndexOf('.');
        if (dot >= 0 && dot < s.Length - 1) s = s[(dot + 1)..];
        var us = s.IndexOf('_');
        if (us > 0) s = s[..us];
        return s.Length > 0 ? char.ToUpper(s[0]) + s[1..] : s;
    }

    /// <summary>The player lets other apps move the playhead (YouTube in Chrome/Brave/Edge, Spotify, Media Player …).</summary>
    public bool CanSeek
    {
        get
        {
            if (_usingWindow) return _players?.Current?.CanSeek == true && Duration > TimeSpan.Zero;
            if (_session is null || Duration <= TimeSpan.Zero) return false;
            try { return _session.GetPlaybackInfo()?.Controls?.IsPlaybackPositionEnabled == true; }
            catch { return false; }
        }
    }

    /// <summary>Jump to a position in the current track. Returns false if the player refused.</summary>
    public async Task<bool> SeekAsync(TimeSpan position)
    {
        var s = _session;
        if (position < TimeSpan.Zero) position = TimeSpan.Zero;
        if (Duration > TimeSpan.Zero && position > Duration) position = Duration - TimeSpan.FromSeconds(1);
        if (_usingWindow)
        {
            if (_players is null || !await _players.SeekAsync(position)) return false;
            _head = _head with { At = position, When = DateTimeOffset.UtcNow };
            Changed?.Invoke();
            return true;
        }
        if (s is null) return false;
        try
        {
            var start = s.GetTimelineProperties()?.StartTime ?? TimeSpan.Zero;
            var ok = await s.TryChangePlaybackPositionAsync((start + position).Ticks);
            if (ok)
            {
                // Show the new position at once; the player's own timeline update follows shortly.
                _head = _head with { At = position, When = DateTimeOffset.UtcNow };
                Changed?.Invoke();
            }
            return ok;
        }
        catch (Exception ex) { Log.Warn("Seek failed: " + ex.Message); return false; }
    }

    /// <summary>The player lets other apps set how fast it plays. Few do: browsers and Spotify don't.</summary>
    public bool CanChangeSpeed
    {
        get
        {
            if (_usingWindow || _session is null) return false;
            try { return _session.GetPlaybackInfo()?.Controls?.IsPlaybackRateEnabled == true; }
            catch { return false; }
        }
    }

    /// <summary>Play this fast. Returns false if the player refused.</summary>
    public async Task<bool> SetSpeedAsync(double rate)
    {
        var s = _session;
        if (s is null || !CanChangeSpeed) return false;
        try { return await s.TryChangePlaybackRateAsync(rate); }   // the player says what became of it, and the island shows that
        catch (Exception ex) { Log.Warn("Speed: " + ex.Message); return false; }
    }

    /// <summary>A short message for the user when a control can't be carried out (shown in the island).</summary>
    public event Action<string>? Hint;

    private bool WindowControl(byte key)
    {
        if (!_usingWindow || _players is null) return false;
        if (_players.Control(key, _all.Count > 0) is { } why) Hint?.Invoke(why);
        return true;
    }

    /// <summary>Asks the player, or presses the keyboard's own key when there is none to ask. A player that says no and does nothing is told of.</summary>
    private async Task Ask(Func<GlobalSystemMediaTransportControlsSession, Windows.Foundation.IAsyncOperation<bool>> what, byte key)
    {
        if (_session is not { } player) { Key(key); return; }
        try
        {
            var before = (Title, Artist, IsPlaying);
            if (await what(player)) return;
            await Task.Delay(800);   // some say no and do it all the same
            if (_session == player && before == (Title, Artist, IsPlaying)) Hint?.Invoke(Lang.T("This player doesn't allow that now"));
        }
        catch (Exception ex) { Log.WarnOnce("Asking the player", ex); Key(key); }
    }

    public async void PlayPause()
    {
        if (WindowControl(Native.VK_MEDIA_PLAY_PAUSE)) return;
        await Ask(s => s.TryTogglePlayPauseAsync(), Native.VK_MEDIA_PLAY_PAUSE);
    }

    /// <summary>Any app plays, shown or not.</summary>
    internal bool AnyPlaying => IsPlaying || _players?.Current?.Playing == true || _all.ToList().Any(SessionPlaying);

    /// <summary>Pauses every app that plays, not only the one shown. False when something plays on.</summary>
    internal async Task<bool> PauseAllAsync()
    {
        var paused = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Players answer first and fall silent later (one that is judged by its sound takes three seconds), and behind
        // the one that stops another may turn up. So: until it has been quiet for a second, at most six.
        for (int round = 0, quiet = 0; round < 15; round++)
        {
            foreach (var s in _all.ToList())
            {
                if (round % 5 != 0 || !SessionPlaying(s)) continue;
                try { if (await s.TryPauseAsync()) paused.Add(FriendlySource(s.SourceAppUserModelId)); }
                catch (Exception ex) { Log.Warn("Pausing a player: " + ex.Message); }
            }
            // Its button is a toggle: pressed once, never twice.
            if (_players?.Current is { Playing: true } window && paused.Add(window.App)) _players.Control(Native.VK_MEDIA_PLAY_PAUSE, _all.Count > 0);
            await Task.Delay(400);
            quiet = AnyPlaying ? 0 : quiet + 1;
            if (quiet == 3) return true;
        }
        return false;
    }

    public async void Next()
    {
        if (WindowControl(Native.VK_MEDIA_NEXT_TRACK)) return;
        await Ask(s => s.TrySkipNextAsync(), Native.VK_MEDIA_NEXT_TRACK);
    }

    public async void Previous()
    {
        if (WindowControl(Native.VK_MEDIA_PREV_TRACK)) return;
        await Ask(s => s.TrySkipPreviousAsync(), Native.VK_MEDIA_PREV_TRACK);
    }

    /// <summary>Turn the player's shuffle on or off. False when the player refused or doesn't allow it.</summary>
    public async Task<bool> ToggleShuffleAsync()
    {
        var s = _session;
        if (s is null || _usingWindow || !CanShuffle) return false;
        try
        {
            var want = !(Shuffle ?? false);
            if (!await s.TryChangeShuffleActiveAsync(want)) return false;
            Shuffle = want;
            Changed?.Invoke();
            return true;
        }
        catch (Exception ex) { Log.Warn("Shuffle: " + ex.Message); return false; }
    }

    /// <summary>Repeat off → the whole list → this song → off.</summary>
    public async Task<bool> CycleRepeatAsync()
    {
        var s = _session;
        if (s is null || _usingWindow || !CanRepeat) return false;
        try
        {
            var next = NextRepeat(Repeat);
            if (!await s.TryChangeAutoRepeatModeAsync((Windows.Media.MediaPlaybackAutoRepeatMode)(int)next)) return false;
            Repeat = next;
            Changed?.Invoke();
            return true;
        }
        catch (Exception ex) { Log.Warn("Repeat: " + ex.Message); return false; }
    }

    internal static MediaRepeat NextRepeat(MediaRepeat? now) => now switch
    {
        MediaRepeat.List => MediaRepeat.Track,
        MediaRepeat.Track => MediaRepeat.Off,
        _ => MediaRepeat.List,
    };

    // Fallback when no media session exists: the standard hardware media keys.
    internal static void Key(byte vk)
    {
        Native.keybd_event(vk, 0, 1, UIntPtr.Zero);
        Native.keybd_event(vk, 0, 3, UIntPtr.Zero);
    }
}
