using System.Windows;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;

namespace WinOrbit.Island;

// The words: finding them, moving them in time, and lyrics of your own.
public sealed partial class MusicMode
{
    private double CurrentNudge => S.NudgeFor(_songKey);
    private double Shift => S.ShiftFor(_songKey);
    private bool _quietOnly = true, _introShown = true;

    private void ReloadLyrics() { _lyricsWords = null; _ = LoadLyricsAsync(); }
    private void OnWordsRenewed() => _ = LoadLyricsAsync();

    private async Task LoadLyricsAsync()
    {
        var m = _m;
        LyricsService.Recording? heard = m.HasTrack ? LyricsService.Recording.From(m.Title, m.Artist, m.Album, m.Duration) : null;
        var words = m is SamplePlayer sample ? sample.Words : Hub.Lyrics.Follow(heard, _lyricsWords is null);
        var sameSong = _lyricsWords is not null && LyricsSong.Same(_lyricsSong, heard);
        if (sameSong && words == _lyricsWords) return;
        _lyricsSong = heard;
        _lyricsWords = words;
        var version = ++_lyricsVersion;
        if (!sameSong) SetWords([], null);   // another recording of the same song keeps its words until the new ones are here
        if (!m.HasTrack) { Note(""); return; }
        if (!words.IsCompleted && _quietOnly) Note(Lang.T("Looking for the words…"));
        var lines = await words;
        if (version != _lyricsVersion) return;
        var sung = lines is { Count: > 0 } ? LyricTiming.Build(lines, m.Duration.TotalSeconds) : [];
        var plain = sung.Count == 0 && m is not SamplePlayer ? Hub.Lyrics.Plain : null;
        SetWords(sung, plain);
        if (sung.Count > 0 || plain is not null) return;
        if (Hub.Lyrics.Enabled) Note(CanOwn && Hub.Lyrics.TurnedDown(_m.Title, _m.Artist) ? Lang.T("You turned the words off for this song. The options bring them back.") : Lang.T("No words found for this song."));
        else Note(Lang.T("See the words in time with the song? WinOrbit looks them up at lrclib.net, a free lyrics site. It sends the song’s title, artist, album and length, and nothing about you."), ask: true);
    }

    private void SetWords(IReadOnlyList<SungLine> lines, string? plain)
    {
        _lines = lines;
        _chorus = SongShape.Chorus(lines);
        _plain = plain;
        _clock = new SongClock();
        _quietOnly = lines.Count == 0 && plain is null;
        ShowStage();
        ShowPanel();
        if (plain is not null) Hint(Hub.Lyrics.Placing ? Lang.T("These words were timed to another version. WinOrbit is listening for where they go.")
            : Lang.T("These words have no times, so they don’t follow the song. Scroll to read them."));
    }

    private void Note(string text, bool ask = false)
    {
        _note.Text = text;
        _note.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _ask.Visibility = ask ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowStage()
    {
        var stage = Stage;
        _spokenLine = -2;   // say it again: another song or look
        _fall.Snap();
        foreach (var s in _stages.Values) if (!ReferenceEquals(s, stage)) s.Show([]);
        if (_plain is not null) _column.ShowPlain(_plain); else stage.Show(_lines);
        if (_stageHost.Children.Count == 0 || !ReferenceEquals(_stageHost.Children[0], stage)) { _stageHost.Children.Clear(); _stageHost.Children.Add(stage); }
        _look.Text = MusicLook.Find(S.Style).Name;
        _picker.Pick(S.Style);
        ShowPicker();
        ShowIntro(_quietOnly);
        if (_quietOnly) stage.Spoken = ""; else Note("");
        Frame();
    }

    private Rect _cardSpace;

    /// <summary>Before the first word is due, the cover and title have the screen.</summary>
    /// <returns>Song seconds until they leave, or 0 when they are not up.</returns>
    private double Intro(double at)
    {
        var until = !ReferenceEquals(Stage, _column) && _lines.Count > 0 ? Math.Max(0, _lines[0].At - 1.2 - at) : 0;
        ShowIntro(until > 0);
        return until;
    }

    private void ShowIntro(bool on)
    {
        if (on == _introShown) return;
        _introShown = on;
        _quiet.IsHitTestVisible = on;
        Motion.To(_quiet, OpacityProperty, on ? 1 : 0, on ? 400 : 700);
    }

    /// <summary>The clock makes room for looks that fill the screen, and comes back in long pauses.</summary>
    private void ShowClock(bool on)
    {
        if (on == _clockShown) return;
        _clockShown = on;
        Motion.To(_clockBox, OpacityProperty, on ? 1 : 0, on ? 500 : 250);
    }
    private bool _clockShown = true;

    private void PickStyle(string style)
    {
        S.Style = style;
        Hub.Store.Save();
        if (_plain is not null && style != "lines") Hint(Lang.T("This song’s words have no times, so they can only be shown as lines"));
        ShowStage();
    }

    private void Nudge(double by)
    {
        if (_songKey.Length == 0 || _lines.Count == 0) return;
        S.SetNudge(_songKey, CurrentNudge + by);
        Hub.Store.Save();
        ShowPanel();
        Hint(Lang.F($"Words {NudgeText(CurrentNudge)}"));
        _fall.Snap();   // other words may be due now
        Frame();
    }

    internal static string NudgeText(double seconds) => Math.Abs(seconds) < 0.05 ? Lang.T("on time") : $"{Math.Abs(seconds):0.0} s {(seconds < 0 ? Lang.T("sooner") : Lang.T("later"))}";

    private bool _trying;
    private async void TryOthers()
    {
        if (_trying) return;
        _trying = true;
        try
        {
            Hint(Lang.T("Looking for other words…"));
            var answer = await Hub.Lyrics.TryOthersAsync();
            if (_closing) return;
            if (answer is LyricsService.Others.Found) Hint(_plain is null ? Lang.T("Are these better? They are kept for this song") : Lang.T("Other words, but without times. They are kept for this song"));
            else if (answer is LyricsService.Others.Timing) Hint(Lang.T("The same words with other times. They are kept for this song"));
            else if (answer is LyricsService.Others.First) Hint(Lang.T("That was the last one, so here is the first again"));
            else if (answer is LyricsService.Others.None) Hint(Lang.T("There are no other words for this song. You can add a lyrics file, or hide these"));
            else if (answer is LyricsService.Others.NoAnswer) Hint(Lang.T("The lyrics site didn’t answer. Try again in a moment"));
        }
        catch (Exception ex) { Log.WarnOnce("Other lyrics", ex); }
        finally { _trying = false; }
    }

    private void HideWords()
    {
        if (!CanOwn) return;
        var hide = _lines.Count > 0 || _plain is not null;
        if (!hide && !Hub.Lyrics.TurnedDown(_m.Title, _m.Artist)) return;   // a second press, while they are being looked up
        Hub.Lyrics.Hide(_m.Title, _m.Artist, hide);
        Hint(hide ? Lang.T("No words for this song from now on") : Lang.T("Looking for the words…"));
        ShowPanel();
    }

    // ------------------------------------------------------------------ your own lyrics

    /// <summary>Lyrics are kept by title, which some players (a video in a browser, now and then) don't tell.</summary>
    private bool CanOwn => _m is not SamplePlayer && _m.HasTrack && !string.IsNullOrWhiteSpace(_m.Title);
    private bool HasOwn => CanOwn && Hub.Lyrics.Own?.For(_m.Title, _m.Artist) is not null;

    private void OwnFile()
    {
        if (!CanOwn) { HintNoSong(); return; }
        if (HasOwn)
        {
            if (Hub.Lyrics.Own!.Remove(_m.Title, _m.Artist)) { Hint(Lang.T("Your lyrics file was removed from this song")); Hub.Lyrics.OwnChanged(); ShowPanel(); }
            else Hint(Lang.T("The lyrics file couldn’t be removed"));
            return;
        }
        // The next song may start while the user is still choosing.
        var (title, artist, name) = (_m.Title, _m.Artist, _m.DisplayTitle);
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = Lang.F($"Choose a lyrics file for {name}"), Filter = Lang.T("Synced lyrics") + " (*.lrc)|*.lrc|" + Lang.T("Text files") + " (*.txt)|*.txt" };
        if (dialog.ShowDialog(this) == true) AddOwn(title, artist, name, dialog.FileName);
    }

    private void HintNoSong() => Hint(_m is SamplePlayer || !_m.HasTrack ? Lang.T("Play a song first, then add its lyrics") : Lang.F($"{_m.Source} doesn’t say which song this is, so its lyrics can’t be kept"));

    private void AddOwn(string title, string artist, string name, string file)
    {
        if (_closing) return;
        if (Hub.Lyrics.Own?.Add(title, artist, file) is { } problem) { Hint(problem); return; }
        Hint(Lang.F($"Lyrics added to {name}"));
        Hub.Lyrics.OwnChanged();
        ShowPanel();
    }

    /// <summary>The one lyrics file or picture being dragged in, if that is what it is.</summary>
    private static string? Dropped(DragEventArgs e) =>
        e.Data.GetData(DataFormats.FileDrop) is string[] { Length: 1 } files && (System.IO.Path.GetExtension(files[0]).ToLowerInvariant() is ".lrc" or ".txt" || MusicBackdrop.IsPicture(files[0])) ? files[0] : null;

    protected override void OnDragOver(DragEventArgs e)
    {
        base.OnDragOver(e);
        e.Effects = Dropped(e) is null ? DragDropEffects.None : DragDropEffects.Copy;
        e.Handled = true;
    }

    protected override void OnDrop(DragEventArgs e)
    {
        base.OnDrop(e);
        e.Handled = true;
        if (Dropped(e) is not { } file) return;
        if (MusicBackdrop.IsPicture(file)) UsePicture(file);
        else if (CanOwn) AddOwn(_m.Title, _m.Artist, _m.DisplayTitle, file); else HintNoSong();
    }
}
