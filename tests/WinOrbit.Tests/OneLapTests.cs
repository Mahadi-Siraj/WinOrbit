using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Interop;
using WinOrbit.Island;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

[Collection(DataFolderTests.Name)]
public class OneLapTests
{
    private static readonly TimeSpan Block = TimeSpan.FromMinutes(25);
    private static readonly Size Island = new(120, 38);

    private static Native.RECT Rect(int left, int top, int width, int height) => new() { Left = left, Top = top, Right = left + width, Bottom = top + height };

    private static LapPath Path(string edge, Native.RECT bounds, double along = 0, double scale = 1, Native.RECT? work = null) =>
        LapPath.For(edge, (along, 8), false, Island, 1, bounds, work ?? bounds, scale);

    /// <summary>Every kind of screen: usual, to the left of and above the main one, portrait, and with other scaling.</summary>
    public static TheoryData<string, int, int, int, int, double, double> Screens()
    {
        var all = new TheoryData<string, int, int, int, int, double, double>();
        foreach (var edge in new[] { "Top", "Bottom", "Left", "Right" })
            foreach (var along in new[] { 0.0, -260, 9999 })
            {
                all.Add(edge, 0, 0, 1920, 1080, 1, along);
                all.Add(edge, -2560, -300, 2560, 1440, 1.5, along);
                all.Add(edge, -1080, 0, 1080, 1920, 1.25, along);
            }
        return all;
    }

    [Theory, MemberData(nameof(Screens))]
    public void It_leaves_from_the_middle_of_the_island_and_comes_home_there(string edge, int left, int top, int width, int height, double scale, double along)
    {
        var bounds = Rect(left, top, width, height);
        var path = Path(edge, bounds, along, scale);
        var limit = IslandWindow.AlongLimit(edge, bounds, scale);
        var x = left + width / 2.0 + Math.Clamp(along, -limit, limit) * scale;
        var y = top + height / 2.0 + Math.Clamp(along, -limit, limit) * scale;
        var expected = edge switch
        {
            "Bottom" => new Point(x, top + height - (8 + 19) * scale),
            "Left" => new Point(left + (8 + 60) * scale, y),
            "Right" => new Point(left + width - (8 + 60) * scale, y),
            _ => new Point(x, top + (8 + 19) * scale)
        };
        foreach (var gone in new[] { 0, path.Round })
        {
            Assert.InRange((path.At(gone) - expected).Length, 0, 1);
            Assert.Equal(0, path.Shine(gone));
        }
        Assert.Equal(1, path.Shine(path.Gone(0)));
        Assert.Equal(1, path.Shine(path.Gone(1)));
    }

    [Theory, MemberData(nameof(Screens))]
    public void It_keeps_to_the_very_edge_at_one_speed_through_the_corners(string edge, int left, int top, int width, int height, double scale, double along)
    {
        var path = Path(edge, Rect(left, top, width, height), along, scale);
        var track = path.Track;
        const int steps = 4000;
        var step = (path.Gone(1) - path.Gone(0)) / steps;
        var corners = 0;
        var before = path.At(path.Gone(0));
        for (var i = 1; i <= steps; i++)
        {
            var at = path.At(path.Gone((double)i / steps));
            var toEdge = new[] { at.X - track.X, track.X + track.Width - at.X, at.Y - track.Y, track.Y + track.Height - at.Y }.Min();
            Assert.InRange(toEdge, -0.001, 0.001);
            var (dx, dy) = (Math.Abs(at.X - before.X), Math.Abs(at.Y - before.Y));
            Assert.Equal(step, dx + dy, 6);   // along the edge, also when a step goes round a corner
            if (dx > 0.001 && dy > 0.001) corners++;
            before = at;
        }
        Assert.InRange(corners, 0, 4);
        Assert.Equal(step * steps / Block.TotalSeconds, path.Speed(Block), 6);
    }

    [Fact]
    public void It_goes_clockwise()
    {
        var bounds = Rect(0, 0, 1920, 1080);
        Assert.True(path("Top").At(path("Top").Gone(0.1)).X > 960);
        Assert.True(path("Right").At(path("Right").Gone(0.1)).Y > 540);
        Assert.True(path("Bottom").At(path("Bottom").Gone(0.1)).X < 960);
        Assert.True(path("Left").At(path("Left").Gone(0.1)).Y < 540);
        LapPath path(string edge) => Path(edge, bounds);
    }

    [Fact]
    public void The_island_above_the_taskbar_is_still_where_it_starts()
    {
        var path = Path("Bottom", Rect(0, 0, 1920, 1080), work: Rect(0, 0, 1920, 1032));
        Assert.InRange(path.At(0).Y, 1032 - 28, 1032 - 26);
        Assert.InRange(path.At(path.Gone(0)).Y, 1074, 1080);
    }

    [Theory, MemberData(nameof(Screens))]
    public void Its_window_and_the_notch_stay_on_their_own_screen(string edge, int left, int top, int width, int height, double scale, double along)
    {
        var bounds = Rect(left, top, width, height);
        var path = Path(edge, bounds, along, scale);
        for (var i = 0; i <= 200; i++)
        {
            var dot = path.At(path.Round * i / 200);
            var box = LapPath.Box(dot, 60, bounds);
            Assert.True(box.X >= bounds.Left && box.Y >= bounds.Top && box.X + box.Width <= bounds.Right && box.Y + box.Height <= bounds.Bottom);
            Assert.InRange(dot.X, box.X, box.X + box.Width);
            Assert.InRange(dot.Y, box.Y, box.Y + box.Height);

            var gone = path.Gone(i / 200.0);
            var at = path.At(gone);
            var notch = path.Notch(gone, bounds, scale);
            Assert.True(notch.X >= bounds.Left && notch.Y >= bounds.Top && notch.X + notch.Width <= bounds.Right && notch.Y + notch.Height <= bounds.Bottom);
            Assert.True(notch.X == bounds.Left || notch.Y == bounds.Top || notch.X + notch.Width == bounds.Right || notch.Y + notch.Height == bounds.Bottom);
            // The dot passes over it.
            Assert.InRange(at.X, notch.X - 1, notch.X + notch.Width + 1);
            Assert.InRange(at.Y, notch.Y - 1, notch.Y + notch.Height + 1);
        }
    }

    [Fact]
    public void The_notch_is_the_first_event_before_the_session_ends()
    {
        var now = new DateTime(2026, 5, 4, 10, 0, 0);
        CalendarEvent At(string? time, int day = 4) => new() { Date = new DateTime(2026, 5, day), Time = time is null ? null : TimeSpan.Parse(time), Title = "x" };
        TimeSpan? First(params CalendarEvent[] events) => LapPath.Meeting(events, now, Block);
        Assert.Equal(TimeSpan.FromMinutes(15), First(At("10:20"), At("10:15"), At("09:59")));
        Assert.Null(First());
        Assert.Null(First(At("10:25")));          // it starts as the session ends
        Assert.Null(First(At("10:00")));          // it has started
        Assert.Null(First(At(null)));             // all day
        Assert.Null(First(At("10:15", 5)));       // tomorrow
    }

    [Fact]
    public void Pausing_rolls_to_a_stop_and_going_on_never_steps_back()
    {
        const double speed = 5;
        var coast = LapPath.Coast(speed);
        var stop = new LapGlide(-coast, LapPath.Stop, LapGlide.Slow);
        Assert.Equal(-coast, stop.Left(0));
        Assert.Equal(speed, (stop.Left(0.001) - stop.Left(0)) / 0.001, 1);   // no jolt: it begins at the speed it had
        Assert.Equal(0, stop.Left(LapPath.Stop));
        var go = new LapGlide(coast, LapPath.Stop, LapGlide.Slow);
        double last = coast;
        for (var t = 0.0; t <= 0.6; t += 0.01)
        {
            var at = speed * t + go.Left(t);
            Assert.True(at >= last - 1e-9);
            last = at;
        }
    }

    [Fact]
    public void Glides_end_where_they_should_and_no_time_means_at_once()
    {
        foreach (var ease in new Func<double, double>[] { LapGlide.Slow, LapGlide.Out, LapGlide.InOut })
        {
            Assert.Equal(0, ease(0), 9);
            Assert.Equal(1, ease(1), 9);
        }
        Assert.True(default(LapGlide).Over(0));
        Assert.Equal(0, default(LapGlide).Left(0));
    }

    [Fact]
    public void It_waits_until_there_is_a_whole_pixel_to_go()
    {
        var path = Path("Top", Rect(0, 0, 1920, 1080));
        var speed = path.Speed(Block);
        Assert.InRange(speed, 2, 5);   // a few tiny moves a second, not sixty
        Assert.Equal(1 / speed, path.Next(300, speed, false)!.Value.TotalSeconds, 3);
        Assert.Equal(0.25 / speed, path.Next(300.75, speed, false)!.Value.TotalSeconds, 3);
        Assert.Equal(1, path.Next(300, speed, true)!.Value.TotalSeconds);          // saving power
        Assert.Equal(0.015, path.Next(300, 400, false)!.Value.TotalSeconds, 3);    // never a busy loop
        Assert.Equal(60, path.Next(300, 0.001, false)!.Value.TotalSeconds);
        Assert.Null(path.Next(path.Gone(1), speed, false));
        Assert.Null(path.Next(300, 0, false));
    }

    [Fact]
    public void Reduced_Motion_takes_one_step_a_minute()
    {
        var minute = TimeSpan.FromMinutes(1);
        Assert.Equal(TimeSpan.Zero, LapPath.StillTime(TimeSpan.FromSeconds(59.9), minute));
        Assert.Equal(minute, LapPath.StillTime(minute, minute));
        Assert.Equal(minute * 24, LapPath.StillTime(TimeSpan.FromSeconds(24 * 60 + 59), minute));
        Assert.Equal(Block, LapPath.StillTime(Block, minute));
    }

    [Fact]
    public void Moving_the_island_keeps_the_dot_where_it_was_on_the_screen()
    {
        var bounds = Rect(-1920, 0, 1920, 1080);
        var (old, now) = (Path("Top", bounds), Path("Right", bounds, 100));
        var gone = old.Gone(0.5);
        Assert.InRange((now.At(now.From(old, gone)) - old.At(gone)).Length, 0, 0.001);
    }

    [Fact]
    public void Pausing_tells_everyone() => SettingsDesk.Run(() =>
    {
        var t = Hub.Timers;
        t.SetMode(TimerMode.Focus);
        t.Toggle();
        var told = 0;
        void Count() => told++;
        t.Changed += Count;
        try { t.Toggle(); Assert.Equal((false, 1), (t.Running, told)); }
        finally { t.Changed -= Count; t.Reset(); }
    });

    [Fact]
    public void Changing_ten_more_changes_only_that_block() => SettingsDesk.Run(() =>
    {
        var t = Hub.Timers;
        var usual = t.FocusMinutes;
        try
        {
            t.SetMode(TimerMode.Focus, 50);
            t.Adjust(5);
            Assert.Equal(55, t.FocusMinutes);
            t.SetMode(TimerMode.Break);
            t.MoreFocus(10);
            t.Toggle();
            t.Adjust(5);
            t.Adjust(5);
            Assert.Equal((TimeSpan.FromMinutes(20), 55), (t.Total, t.FocusMinutes));
        }
        finally { t.SetMode(TimerMode.Focus, usual); }
    });

    [Fact]
    public void Changing_a_paused_timer_keeps_its_time_and_its_name() => SettingsDesk.Run(() =>
    {
        var t = Hub.Timers;
        t.SetCountdown(TimeSpan.FromMinutes(20), "Tea");
        t.Start();
        t.Ago(TimeSpan.FromMinutes(12));
        t.Stop();
        t.Adjust(5);
        Assert.Equal((TimeSpan.FromMinutes(25), "Tea", 13.0), (t.Total, t.Label, Math.Round(t.Remaining.TotalMinutes, 1)));
        t.Adjust(-5);
        t.Adjust(-5);
        Assert.Equal((TimeSpan.FromMinutes(15), 3.0), (t.Total, Math.Round(t.Remaining.TotalMinutes, 1)));
        t.Adjust(-5);   // twelve minutes are gone: there is no ten-minute timer to go back to
        Assert.Equal((TimeSpan.FromMinutes(15), 3.0), (t.Total, Math.Round(t.Remaining.TotalMinutes, 1)));
        t.SetCountdown(TimeSpan.FromHours(4));
        t.Adjust(5);
        Assert.Equal(TimeSpan.FromHours(4), t.Total);   // more never means less
        t.Reset();
    });

    [Fact]
    public void The_usual_lengths_are_still_there_after_a_restart() => SettingsDesk.Run(() =>
    {
        Assert.Equal((25, 5), (Hub.Timers.FocusMinutes, Hub.Timers.BreakMinutes));
        Hub.Timers.SetMode(TimerMode.Focus, 50);
        Hub.Timers.BreakMinutes = 10;
        Hub.Timers.SetMode(TimerMode.Focus, 45, remember: false);
        Hub.Store.Flush();
        var next = new Store();
        next.Load();
        var t = new TimerService(next);
        Assert.Equal((50, 10, TimeSpan.FromMinutes(50)), (t.FocusMinutes, t.BreakMinutes, t.Total));
        var odd = System.Text.Json.JsonSerializer.Deserialize<GeneralSettings>("""{"FocusMinutes":0,"BreakMinutes":900}""")!;
        Assert.Equal((1, 60), (odd.FocusMinutes, odd.BreakMinutes));
    });

    [Fact]
    public void Ten_more_is_focus_of_its_own_and_keeps_the_usual_length() => SettingsDesk.Run(() =>
    {
        var t = Hub.Timers;
        t.SetMode(TimerMode.Focus, 50);
        t.SetMode(TimerMode.Break);
        t.MoreFocus(10);
        Assert.Equal((TimerMode.Focus, true, TimeSpan.FromMinutes(10), 50), (t.Mode, t.Running, t.Total, t.FocusMinutes));
        t.Stop();
        t.Reset();
        Assert.Equal(TimeSpan.FromMinutes(50), t.Total);   // the next block is a usual one again
        t.SetMode(TimerMode.Countdown, 5);
        t.Start();
        t.MoreFocus(10);   // a card that waited: what has begun since goes on
        Assert.Equal(TimerMode.Countdown, t.Mode);
        t.Reset();
    });

    [Fact]
    public void The_switch_is_off_until_you_ask_for_it() => Assert.False(new IslandSettings().OneLap);

    /// <summary>A lap with real windows, on a screen that isn't there.</summary>
    private static void OnDesk(Action<OneLap, Func<Window[]>, Action<LapPath>> check, bool open = false) => SettingsDesk.Run(() =>
    {
        int x = Monitors.All().Min(m => m.Bounds.Left) - 1400;
        var bounds = Rect(x, 0, 800, 600);
        var screen = new MonitorInfo(IntPtr.Zero, "test", bounds, bounds, false, 1);
        var path = Path("Top", bounds);
        var ui = Dispatcher.CurrentDispatcher;
        Window[] Windows() => PresentationSource.CurrentSources.OfType<HwndSource>()
            .Where(s => s.Dispatcher == ui).Select(s => s.RootVisual).OfType<Window>().Where(w => w.IsVisible).ToArray();
        (Hub.Settings.Island.Enabled, Hub.Settings.Island.OneLap) = (true, true);
        Hub.Foreground.Dispose();   // a real full-screen app on this PC is no part of the test
        var panel = open ? EdgeLight.Strip(new Int32Rect(x + 200, 8, 400, 200), 1, new Border()) : null;
        panel?.Show();
        var lap = new OneLap(ui, _ => new LapStart(screen, path, panel is null ? IntPtr.Zero : new WindowInteropHelper(panel).Handle));
        try { check(lap, Windows, p => path = p); }
        finally { Hub.Timers.Reset(); lap.Close(); panel?.Close(); }
        Assert.Empty(Windows());
        // Your day and the reminders listen too, for as long as the app runs. The lap must be gone.
        foreach (var name in new[] { "Changed", "Completed" })
            Assert.All((typeof(TimerService).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(Hub.Timers) as Delegate)?.GetInvocationList() ?? [],
                d => Assert.DoesNotContain(nameof(OneLap), d.Method.DeclaringType!.FullName!));
    });

    private static void Wait(double seconds)
    {
        var wait = new DispatcherFrame();
        var end = new DispatcherTimer(TimeSpan.FromSeconds(seconds), DispatcherPriority.Background, (_, _) => wait.Continue = false, Dispatcher.CurrentDispatcher);
        Dispatcher.PushFrame(wait);
        end.Stop();
    }

    private static Native.RECT Spot(Window w) { Native.GetWindowRect(new WindowInteropHelper(w).Handle, out var r); return r; }
    private static void Set(object on, string name, object value) => on.GetType().GetProperty(name)!.SetValue(on, value);

    [Fact]
    public void Only_a_focus_session_has_a_dot_and_resetting_takes_it_away_at_once() => OnDesk((lap, windows, _) =>
    {
        lap.Apply();
        Assert.Empty(windows());
        Hub.Timers.Start();
        var dot = Assert.Single(windows());
        Assert.False(dot.IsActive || dot.IsHitTestVisible || dot.ShowInTaskbar);
        Native.GetWindowRect(new WindowInteropHelper(dot).Handle, out var r);
        Assert.InRange(r.Width, 10, 64);   // one tiny window, not one along the edge
        Hub.Timers.Stop();
        Assert.Same(dot, Assert.Single(windows()));
        Hub.Timers.Start();
        Assert.Same(dot, Assert.Single(windows()));
        Hub.Timers.Reset();
        Assert.Empty(windows());
        Hub.Timers.SetMode(TimerMode.Break);
        Hub.Timers.Start();
        Assert.Empty(windows());
        Hub.Timers.SetMode(TimerMode.Focus);
        Hub.Timers.Start();
        Assert.Single(windows());
        Hub.Settings.Island.OneLap = false;
        lap.Apply();
        Assert.Empty(windows());
    });

    [Fact]
    public void An_event_puts_one_notch_on_the_edge_and_it_goes_with_the_dot() => OnDesk((lap, windows, _) =>
    {
        var soon = DateTime.Now.AddMinutes(12);
        Hub.Store.Data.Events.Add(new CalendarEvent { Date = soon.Date, Time = soon.TimeOfDay, Title = "x" });
        lap.Apply();
        Hub.Timers.Start();
        Assert.Equal(2, windows().Length);
        Hub.Store.Data.Events.Clear();
        lap.Apply();
        Assert.Single(windows());
    });

    [Fact]
    public void The_preview_leaves_the_timer_alone_and_works_with_the_switch_off() => OnDesk((lap, windows, _) =>
    {
        Hub.Settings.Island.OneLap = false;
        lap.Apply();
        lap.Preview();
        Assert.Equal(2, windows().Length);
        Assert.False(Hub.Timers.IsActive);
        lap.Preview();
        Assert.Equal(2, windows().Length);
    });

    [Fact]
    public void At_the_end_it_goes_home_and_every_window_is_gone() => OnDesk((lap, windows, _) =>
    {
        Hub.Settings.Island.OneLap = false;
        lap.Preview(TimeSpan.FromSeconds(0.8));
        Assert.NotEmpty(windows());
        var wait = new DispatcherFrame();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var look = new DispatcherTimer(TimeSpan.FromMilliseconds(20), DispatcherPriority.Background, (_, _) => wait.Continue = lap.Showing && clock.Elapsed < TimeSpan.FromSeconds(8), Dispatcher.CurrentDispatcher);
        Dispatcher.PushFrame(wait);
        look.Stop();
        Assert.Empty(windows());
        Assert.True(clock.Elapsed > TimeSpan.FromSeconds(0.75));
    });

    [Fact]
    public void Moving_the_island_during_a_lap_keeps_the_same_dot() => OnDesk((lap, windows, move) =>
    {
        lap.Apply();
        Hub.Timers.Start();
        var dot = Assert.Single(windows());
        move(Path("Bottom", Rect(Monitors.All().Min(m => m.Bounds.Left) - 1400, 0, 800, 600)));
        lap.Apply();
        Assert.Same(dot, Assert.Single(windows()));
    });

    [Fact]
    public void Nobody_sees_it_over_a_full_screen_app_or_on_a_locked_screen() => OnDesk((lap, windows, _) =>
    {
        lap.Apply();
        Hub.Timers.Start();
        Assert.Single(windows());
        Set(Hub.Foreground, "FullscreenDevice", "test");
        Set(Hub.Foreground, "IsFullscreen", true);
        lap.Apply();
        Assert.Empty(windows());
        Set(Hub.Foreground, "IsFullscreen", false);
        lap.Apply();
        Assert.Single(windows());
        Set(Hub.Power, "Locked", true);
        lap.Apply();
        Assert.Empty(windows());
        lap.Preview();
        Assert.Empty(windows());
        Set(Hub.Power, "Locked", false);
        lap.Apply();
        Assert.Single(windows());   // the session's own, with no notch: the preview is over
    });

    [Fact]
    public void Dot_and_notch_stay_behind_the_open_island_and_where_they_are_when_the_scale_changes() => OnDesk((lap, windows, _) =>
    {
        var panel = Assert.Single(windows());
        var soon = DateTime.Now.AddSeconds(30);   // still in front of the open panel
        Hub.Store.Data.Events.Add(new CalendarEvent { Date = soon.Date, Time = soon.TimeOfDay, Title = "x" });
        lap.Apply();
        Hub.Timers.Start();
        var (dot, notch) = (windows().Single(w => w.Title == "WinOrbit lap"), windows().Single(w => w.Title == "WinOrbit lap notch"));
        var start = Spot(dot).Left;
        Wait(0.8);
        for (var i = 0; i < 40 && Spot(dot).Left <= start + 60; i++) Wait(0.1);   // a busy machine draws it later
        Hub.Timers.Stop();
        Wait(0.6);
        var (dotAt, notchAt) = (Spot(dot), Spot(notch));
        Assert.True(dotAt.Left > start + 60);
        Assert.Equal((4, 14), (notchAt.Width, notchAt.Height));
        Assert.True(Under(dot) && Under(notch));

        foreach (var w in new[] { dot, notch })
            typeof(Window).GetMethod("OnDpiChanged", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(w, [new DpiScale(1, 1), new DpiScale(1.5, 1.5)]);
        Wait(0.1);
        Assert.Equal((dotAt, notchAt), (Spot(dot), Spot(notch)));
        Assert.True(Under(dot) && Under(notch));

        bool Under(Window w)
        {
            var (find, at) = (new WindowInteropHelper(w).Handle, new WindowInteropHelper(panel).Handle);
            while (at != IntPtr.Zero && at != find) at = Native.GetWindow(at, 2);   // the next one below
            return at == find;
        }
    }, open: true);

    [Fact]
    public void Paused_it_does_no_work_at_all() => OnDesk((lap, _, _) =>
    {
        lap.Apply();
        Hub.Timers.Start();
        Wait(0.8);
        Assert.Equal((false, true), Busy());   // between moves only the timer waits
        Hub.Timers.Stop();
        Wait(0.8);
        Assert.Equal((false, false), Busy());

        (bool Frames, bool Timer) Busy() => (((WinOrbit.Design.FrameLoop)Field("_frames")).Running, ((DispatcherTimer)Field("_next")).IsEnabled);
        object Field(string name) => typeof(OneLap).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(lap)!;
    });
}
