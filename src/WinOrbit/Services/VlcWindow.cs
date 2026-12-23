using System.Diagnostics;
using System.Globalization;
using System.Windows.Automation;
using WinOrbit.Core;
using WinOrbit.Interop;

namespace WinOrbit.Services;

/// <summary>What VLC's window shows: the seek slider and the times on either side of it.</summary>
internal readonly record struct VlcReading(double Value, double Maximum, string Elapsed, string Total);

/// <summary>Where the song is. <paramref name="At"/> is the moment it was at <paramref name="Position"/>, in the reader's own seconds.</summary>
/// <param name="Playing">Null until VLC has been watched long enough to tell.</param>
/// <param name="Rate">How fast it plays: 2 is double speed.</param>
internal sealed record VlcTimeline(double Position, double At, double Length, bool? Playing, double Rate = 1)
{
    internal double PositionAt(double now) => Math.Clamp(Playing == true ? Position + (now - At) * Rate : Position, 0, Length);
}

/// <summary>
/// Works out the exact place in the song from what VLC shows. The slider has fine steps but no length, and the labels are
/// cut to whole seconds, so the two are combined; and as VLC only redraws them about three times a second, the
/// freshest of the last few readings counts. Pure, unit tested.
/// </summary>
internal sealed class VlcClock
{
    /// <summary>Readings kept to measure the speed, and how many of the newest say where the song is.</summary>
    private const int Kept = 17, Freshest = 8;
    /// <summary>More than this away from what was expected is a jump, not an old reading.</summary>
    private const double Jump = 0.6, Back = 0.4;
    /// <summary>VLC's highest usual speed.</summary>
    private const double Quickest = 4;

    /// <summary>The length from the file itself (seconds), when the file is known; the label only has whole seconds.</summary>
    internal double? FileLength { get; set; }

    private readonly List<(double Now, double At)> _seen = [];   // the last readings since a pause or a jump
    private double _rate = 1;
    private double _low, _high;                      // the length lies between these
    private string _total = "";
    private VlcReading _last;
    private double _lastAt, _lastNow, _movedAt = double.NegativeInfinity;
    private bool? _playing;

    /// <summary>"02:41", "1:02:03" or "-02:05" (time left) in seconds; null for anything else ("--:--").</summary>
    internal static int? Seconds(string label)
    {
        var parts = label.Trim().TrimStart('-', '\u2212').Split(':');
        if (parts.Length is < 2 or > 3) return null;
        var total = 0;
        foreach (var part in parts)
        {
            if (part.Length is < 1 or > 4 || !int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return null;
            total = total * 60 + n;
        }
        return total;
    }

    internal static bool IsTime(string label) => Seconds(label) is not null || label.Trim() is "--:--" or "-:--";

    /// <summary>The place in the song at this reading, or null when VLC shows no length (a live stream).</summary>
    internal VlcTimeline? Read(VlcReading shown, double now)
    {
        if (Seconds(shown.Elapsed) is not { } elapsed || Seconds(shown.Total) is not { } total || shown.Maximum <= 0) return null;
        var left = shown.Total.Trim() is ['-' or '\u2212', ..];   // the label shows the time left (a click on it in VLC changes that)
        var shortest = left ? elapsed + total : total;
        if (shortest <= 0) return null;
        var longest = shortest + (left ? 2 : 1);
        if (left ? _high <= shortest || _low >= longest || _high == 0 : shown.Total != _total) (_low, _high) = (shortest, longest);
        _total = shown.Total;
        if (shown.Value > 1)
        {
            // This many whole seconds at this step: the length can't be shorter or longer than that allows.
            var low = Math.Max(_low, elapsed * shown.Maximum / (shown.Value + 1));
            var high = Math.Min(_high, (elapsed + 1) * shown.Maximum / (shown.Value - 1));
            (_low, _high) = low < high ? (low, high) : (shortest, longest);
        }
        var length = FileLength is { } f && f > shortest - 1 && f < longest + 1 ? f : (_low + _high) / 2;

        // VLC cuts to whole steps, so the middle of the step is the best guess; in a long film a step is most of a second,
        // and the label's seconds help.
        var at = Math.Clamp((shown.Value + 0.5) / shown.Maximum * length, elapsed, elapsed + 1);
        var step = length / shown.Maximum;
        var first = _movedAt == double.NegativeInfinity;
        if (first) _movedAt = now;
        else if (shown.Value != _last.Value || shown.Elapsed != _last.Elapsed)
        {
            var on = at - _lastAt;
            var jumped = on < -Back || on > Jump + step + Quickest * (now - _lastNow);
            // A jump says nothing about playing: a paused song can be moved too.
            if (jumped) _seen.Clear(); else _playing = true;
            if (_playing == true) _movedAt = now;
        }
        // How long VLC may show the same: a redraw, or a step of the slider in a long film (the label moves every second at most).
        if (now - _movedAt >= Math.Clamp(0.4 + step / _rate, 0.7, 1.2 / Math.Min(1, _rate))) _playing = false;
        (_last, _lastAt, _lastNow) = (shown, at, now);
        if (_playing != true) { _seen.Clear(); return new(at, now, length, _playing, _rate); }

        _seen.Add((now, at));
        if (_seen.Count > Kept) _seen.RemoveAt(0);
        Pace(step);
        var place = at;
        // Another speed is an estimate, and looking far back would add its error up.
        var back = _rate == 1 ? Freshest : 3;
        for (var i = _seen.Count - 2; i >= Math.Max(0, _seen.Count - back); i--)
        {
            var then = _seen[i].At + _rate * (now - _seen[i].Now);
            if (then - at > Math.Max(Jump, step + 0.4)) break;   // older than a small jump back, or than a change of speed
            place = Math.Max(place, then);
        }
        return new(place, now, length, true, _rate);
    }

    /// <summary>The speed VLC plays at, from the line through the last readings. It is only believed when they lie on one.</summary>
    private void Pace(double step)
    {
        var span = _seen[^1].Now - _seen[0].Now;
        if (_seen.Count < 5 || span < 3) return;
        double x = _seen.Average(r => r.Now), y = _seen.Average(r => r.At);
        var rate = _seen.Sum(r => (r.Now - x) * (r.At - y)) / _seen.Sum(r => (r.Now - x) * (r.Now - x));
        if (rate < 0.1 || _seen.Any(r => Math.Abs(r.At - y - rate * (r.Now - x)) > 0.35 + step)) return;
        if (Math.Abs(rate - _rate) > (span >= 7.5 ? 0.035 : 0.04 + 0.3 / span) + 0.1 * step)
            _rate = Math.Abs(rate - 1) < 0.04 ? 1 : Math.Round(rate * 20) / 20;   // VLC's own steps are 0.1 and more
    }
}

/// <summary>
/// VLC 3 tells Windows nothing about the song, but its window can be read like a screen reader reads it (UI Automation): the
/// seek slider and the times next to it. Reading happens on a background thread, twice a second and only while VLC has a song
/// open, because a busy VLC may answer slowly.
/// <para>
/// Play, previous and next use the message Windows sends when one of the buttons under VLC's taskbar picture is
/// clicked. A jump is a click at a place on the seek slider, sent to VLC's window alone: the real pointer doesn't move and VLC
/// doesn't come to the front. Never post WM_APPCOMMAND or keystrokes instead: VLC 3.0.23 crashes on a posted WM_APPCOMMAND
/// (reproduced twice).
/// </para>
/// </summary>
internal sealed class VlcWindow : IDisposable
{
    internal enum Button { Previous, PlayPause, Next }

    /// <summary>The slider's handle, in pixels: VLC leaves half of it free at each end.</summary>
    internal const int Handle = 13;
    private const uint WM_COMMAND = 0x0111, WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202;
    private const int ThumbButtonClicked = 0x1800;
    private static readonly TimeSpan Often = TimeSpan.FromMilliseconds(500), Seldom = TimeSpan.FromSeconds(1), Quiet = TimeSpan.FromSeconds(2), NotFound = TimeSpan.FromSeconds(5);

    private readonly IntPtr _window;
    private readonly Action<VlcTimeline?, bool> _heard;
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly Lock _reading = new();
    private readonly VlcClock _clock = new();
    private AutomationElement? _slider, _elapsed, _total;
    private ValuePattern? _value;

    /// <summary>Seconds on the clock that <see cref="VlcTimeline.At"/> uses.</summary>
    internal static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    /// <param name="heard">Called on a background thread with the place in the song (null when VLC doesn't show it) and whether VLC lets it be changed.</param>
    internal VlcWindow(IntPtr window, Action<VlcTimeline?, bool> heard)
    {
        _window = window;
        _heard = heard;
        _ = Task.Run(LoopAsync);
    }

    /// <summary>Set from the window's own thread, which never waits for VLC.</summary>
    internal double? FileLength { set => Volatile.Write(ref _fileLength, value ?? double.NaN); }
    private double _fileLength = double.NaN;

    /// <summary>Whether this is the player WinOrbit shows. If not, it is looked at less often.</summary>
    internal bool Shown
    {
        set { if (_shown == value) return; _shown = value; if (value) Wake(); }
    }
    private volatile bool _shown = true;

    private async Task LoopAsync()
    {
        try
        {
            var stillFor = 0;   // looks in a row at a paused song
            while (!_stop.IsCancellationRequested)
            {
                VlcTimeline? line;
                bool seekable;
                lock (_reading) (line, seekable) = Look();
                if (_stop.IsCancellationRequested) return;
                _heard(line, seekable);
                stillFor = line is { Playing: false } ? stillFor + 1 : 0;
                var pause = _slider is null ? NotFound : !_shown || stillFor > 30 ? Quiet : stillFor > 0 ? Seldom : Often;
                if (await _wake.WaitAsync(pause, _stop.Token)) _looks = 0;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Log.Warn("Reading VLC's window stopped: " + ex.GetType().Name); }
    }

    /// <summary>Look again now (a button was pressed).</summary>
    internal void Wake() { try { _wake.Release(); } catch (SemaphoreFullException) { } catch (ObjectDisposedException) { } }

    private (VlcTimeline?, bool) Look()
    {
        try
        {
            var length = Volatile.Read(ref _fileLength);
            _clock.FileLength = double.IsNaN(length) ? null : length;
            if (_slider is null)
            {
                _looks = 0;
                if (!Find(AutomationElement.FromHandle(_window), 0)) return (null, false);
            }
            var before = _elapsed!.Current.Name;
            var value = Value();
            var elapsed = _elapsed.Current.Name;
            if (elapsed != before) value = Value();   // VLC moved on between the two
            var line = _clock.Read(new VlcReading(value, 10000, elapsed, _total!.Current.Name), Now);
            if (_looks++ % 4 == 0) _seekable = Track() is not null;
            return (line, line is not null && _seekable);
        }
        catch (Exception ex) when (Gone(ex)) { Forget(); return (null, false); }
    }

    private int _looks;
    private bool _seekable;

    private double Value() => double.TryParse(_value!.Current.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;

    private static bool Gone(Exception ex) => ex is ElementNotAvailableException or InvalidOperationException or System.Runtime.InteropServices.COMException or TimeoutException or ArgumentException;

    private void Forget() { _slider = _elapsed = _total = null; _value = null; }

    /// <summary>The seek slider is the one with a time on either side (the other is the volume).</summary>
    private bool Find(AutomationElement parent, int depth)
    {
        AutomationElement? before = null;
        for (var child = TreeWalker.RawViewWalker.GetFirstChild(parent); child is not null; child = TreeWalker.RawViewWalker.GetNextSibling(child))
        {
            if (_stop.IsCancellationRequested) return false;
            var type = child.Current.ControlType;
            if (type == ControlType.Slider)
            {
                var after = TreeWalker.RawViewWalker.GetNextSibling(child);
                if (before is not null && after is not null && VlcClock.IsTime(before.Current.Name) && VlcClock.IsTime(after.Current.Name)
                    && child.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern))
                {
                    (_slider, _elapsed, _total, _value) = (child, before, after, (ValuePattern)pattern);
                    return true;
                }
            }
            // A playlist can have thousands of rows, each of them an element.
            else if (depth < 12 && type != ControlType.Tree && type != ControlType.Table && type != ControlType.DataGrid && type != ControlType.List && type != ControlType.Menu && type != ControlType.MenuBar
                && Find(child, depth + 1)) return true;
            before = child;
        }
        return false;
    }

    /// <summary>Where the slider is inside VLC's window, or null when it isn't shown (a film filling the screen, VLC's minimal view).</summary>
    private System.Windows.Rect? Track()
    {
        var slider = _slider!.Current;
        var r = slider.BoundingRectangle;
        if (slider.IsOffscreen || r.IsEmpty || r.Width < 40 || r.Height < 4) return null;
        if (!Native.IsIconic(_window))
        {
            var corner = new Native.POINT { X = (int)r.X, Y = (int)r.Y };
            if (!Native.ScreenToClient(_window, ref corner)) return null;
            return new(corner.X, corner.Y, r.Width, r.Height);
        }
        // Windows moves a minimised window far away, but VLC goes on describing it where it was. Its menu bar is in the corner of the window.
        var menu = AutomationElement.FromHandle(_window).FindFirst(TreeScope.Children, new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuBar), new PropertyCondition(AutomationElement.IsOffscreenProperty, false)));
        if (menu is null) return null;
        var origin = menu.Current.BoundingRectangle;
        if (origin.IsEmpty || r.X < origin.X || r.Y < origin.Y) return null;
        r.Offset(-origin.X, -origin.Y);
        return r;
    }

    /// <summary>The pixel on a slider this wide where VLC puts this part of the song.</summary>
    internal static int SliderX(double fraction, double width) =>
        (int)Math.Clamp(Math.Round(Handle / 2.0 + Math.Clamp(fraction, 0, 1) * (width - Handle)), 0, Math.Max(0, width - 1));

    /// <summary>Jump to a moment. False when VLC doesn't show its slider or didn't follow.</summary>
    internal Task<bool> SeekAsync(double seconds) => Task.Run(async () =>
    {
        double length, near;
        try
        {
            lock (_reading)
            {
                if (_slider is null || Look().Item1 is not { } line || Track() is not { } track) return false;
                length = line.Length;
                near = 1 + length / Math.Max(1, track.Width - Handle);   // a pixel, and playing on meanwhile
                var spot = (IntPtr)(((int)(track.Y + track.Height / 2) << 16) | ((int)track.X + SliderX(seconds / length, track.Width) & 0xFFFF));
                Native.PostMessage(_window, WM_LBUTTONDOWN, 1, spot);
                Native.PostMessage(_window, WM_LBUTTONUP, 0, spot);
            }
            for (var i = 0; i < 6; i++)
            {
                await Task.Delay(50, _stop.Token);
                lock (_reading)
                    if (_value is not null && Math.Abs(Value() / 10000 * length - seconds) < near) { Wake(); return true; }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (Gone(ex)) { }
        Wake();
        return false;
    });

    internal void Press(Button button)
    {
        Native.PostMessage(_window, WM_COMMAND, (ThumbButtonClicked << 16) | (int)button, 0);
        Wake();
    }

    public void Dispose()
    {
        _stop.Cancel();
    }
}
