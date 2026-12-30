using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using WinOrbit.Capture;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>
/// Screen capture on the island. While a recording runs, the capsule shows a stop button, a red dot that blinks once
/// a second and the time recorded (it outranks every other live activity, which moves to the side bubble). A
/// finished screenshot or recording arrives as a card with its picture: click to open, drag it into a chat.
/// </summary>
public partial class IslandWindow
{
    private DispatcherTimer? _recTimer;
    private bool _recShown, _recBlink;
    private DateTime _recDemoStart, _recDemoUntil = DateTime.MinValue;

    private bool RecDemo => DateTime.UtcNow < _recDemoUntil;
    private bool RecActive => RecDemo || ScreenCapture.Recording;
    private TimeSpan RecElapsed => RecDemo ? DateTime.UtcNow - _recDemoStart : ScreenCapture.Elapsed;

    private void InitRecord()
    {
        _recTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(0.5) };
        _recTimer.Tick += (_, _) => TickRec();
        ScreenCapture.RecordingChanged += OnRecordingChanged;
        Closed += (_, _) => { ScreenCapture.RecordingChanged -= OnRecordingChanged; _recTimer.Stop(); };
        // Acts on the press, like the microphone button, so it never drags or opens the island.
        CRecStop.Pressed += () =>
        {
            Pop(CRecStop, 0.6);
            if (RecDemo) { _recDemoUntil = DateTime.MinValue; RefreshCompact(); }
            else ScreenCapture.StopRecording();
        };
        IsVisibleChanged += (_, _) => { UpdateRecDrive(); Hub.Island?.TellShowing(); };
    }

    private void OnRecordingChanged()
    {
        if (ScreenCapture.Recording && _expanded) Collapse(true);
        UpdateCaptureTile();
        RefreshCompact();
    }

    private const string StopIcon = "M7,7 L17,7 L17,17 L7,17 Z";

    private static void CaptureTile()
    {
        if (ScreenCapture.Recording) ScreenCapture.StopRecording();
        else ScreenCapture.StartSoon("photo");
    }

    /// <summary>The Control Centre's Screenshot tile is the stop button while a recording runs, when no screenshot can be taken.</summary>
    private void UpdateCaptureTile()
    {
        if (!_quick.TryGetValue("photo", out var tile)) return;
        var recording = ScreenCapture.Recording;
        tile.Label = recording ? Lang.T("Stop recording") : Lang.T("Screenshot");
        tile.Status = recording ? Lang.T("Screen recording") : Lang.T("Pick an area");   // after the label: an icon's tooltip is made of both
        if (tile is QuickTile quick) quick.Glyph = recording ? StopIcon : LineIcons.Frame;
    }

    /// <summary>Called from RefreshCompact.</summary>
    private void UpdateRec(bool show)
    {
        CRec.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show && !_recShown && CNormal.Visibility == Visibility.Visible && !_expanded) { Pop(CRec); Droplet(1); }
        _recShown = show;
        if (show) CRecText.Text = Services.Fmt.Clock(RecElapsed);
        UpdateRecDrive();
    }

    /// <summary>The clock ticks only while the pill is on screen.</summary>
    private void UpdateRecDrive()
    {
        if (_recTimer is null) return;
        var run = _recShown && IsVisible && !_expanded && !_card && !_autoHidden && Hub.Power.IsScreenShowing;
        if (run && !_recTimer.IsEnabled) _recTimer.Start();
        else if (!run) { _recTimer.Stop(); CRecDot.Opacity = 1; }
    }

    private void TickRec()
    {
        if (!RecActive) { RefreshCompact(); return; }
        var text = Services.Fmt.Clock(RecElapsed);
        if (CRecText.Text != text)
        {
            var wider = text.Length != CRecText.Text.Length;
            CRecText.Text = text;
            if (wider) FitCompact();
        }
        // A camera's REC light: on for a second, off for half a second. Reduce motion keeps it lit.
        _recBlink = !_recBlink;
        var target = _recBlink || Motion.Still ? 1.0 : 0.25;
        if (!Motion.Still) Motion.To(CRecDot, OpacityProperty, target, 220);
        else CRecDot.Opacity = target;
    }

    /// <summary>A screenshot or recording WinOrbit just made. Without a file (not kept), the card only says it was copied.</summary>
    internal void ShowCaptured(string? path, ImageSource? thumb, bool video, string detail, bool copied) =>
        ShowOrOwe(() => ShowCapture(path, thumb, video, detail, copied), keeps: true);

    private void ShowCapture(string? path, ImageSource? thumb, bool video, string detail, bool copied)
    {
        var title = video ? Lang.T("Screen recording saved") : ScreenCapture.PhotoTitle(copied, path is not null);
        var glyph = video ? RecordGlyph : Glyph.Photo;
        if (path is null || !File.Exists(path))
        {
            ShowCard(glyph, title, detail, Shot, 4, art: thumb);
            return;
        }
        ShowCard(glyph, title, Lang.F($"{detail} · click to open · drag to share"), Shot, 7, art: thumb,
            onClick: () => OpenFile(path), files: [path], actions: video ? FileActions(path) : PictureActions(path));
    }

    /// <summary>The capsule's centre in screen pixels, where a fresh screenshot flies to.</summary>
    internal Point? CapsuleCentre()
    {
        if (!IsVisible || Pill.ActualWidth < 1) return null;
        try { return Pill.PointToScreen(new Point(Pill.ActualWidth / 2, Pill.ActualHeight / 2)); }
        catch { return null; }
    }

    /// <summary>The glass as it is on the screen now, in pixels.</summary>
    internal Rect? PillBounds()
    {
        if (!IsVisible || Pill.ActualWidth < 1) return null;
        try { return new Rect(Pill.PointToScreen(new Point()), Pill.PointToScreen(new Point(Pill.ActualWidth, Pill.ActualHeight))); }
        catch { return null; }
    }

    /// <summary>A small pulse, when something starts from the island.</summary>
    internal void Nod() { if (IsVisible) Droplet(1); }

    internal const string RecordGlyph = "";   // a video camera

    /// <summary>Preview: a pretend recording for eight seconds; its stop button works and records nothing.</summary>
    private void DemoRecord()
    {
        _recDemoStart = DateTime.UtcNow.AddSeconds(-37);
        _recDemoUntil = DateTime.UtcNow.AddSeconds(8);
        _recShown = false;   // appear with the usual pop
        RefreshCompact();
        _ = Dispatcher.InvokeAsync(async () =>
        {
            await Task.Delay(8100);
            if (!RecDemo) RefreshCompact();
        });
    }
}
