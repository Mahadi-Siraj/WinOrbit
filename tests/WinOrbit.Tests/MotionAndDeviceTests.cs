using System.IO;
using WinOrbit.Design;
using WinOrbit.Island;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class MotionAndDeviceTests
{
    private static (double X, double Peak, double Min) Run(double from, double to, double response, double damping, double seconds, double v0 = 0, double fps = 60)
    {
        double x = from, v = v0, peak = from, min = from;
        var omega = 2 * Math.PI / response;
        for (var t = 0.0; t < seconds; t += 1 / fps)
        {
            Springs.Advance(ref x, ref v, to, omega, damping, 1 / fps);
            peak = Math.Max(peak, x); min = Math.Min(min, x);
        }
        return (x, peak, min);
    }

    [Fact]
    public void Spring_settles_on_its_target()
    {
        var (x, _, _) = Run(38, 290, 0.5, 0.7, 2);
        Assert.InRange(x, 289.9, 290.1);
    }

    [Fact]
    public void Underdamped_spring_overshoots_a_little_critically_damped_does_not()
    {
        var bouncy = Run(0, 100, 0.5, 0.7, 2);
        Assert.InRange(bouncy.Peak, 102, 108);          // about 4.6 % for damping 0.7
        var smooth = Run(0, 100, 0.5, 1.0, 2);
        Assert.True(smooth.Peak <= 100.0001);
    }

    [Fact]
    public void Spring_result_does_not_depend_on_frame_rate()
    {
        var at60 = Run(0, 100, 0.4, 0.74, 0.25, fps: 60);
        var at144 = Run(0, 100, 0.4, 0.74, 0.25, fps: 144);
        Assert.InRange(Math.Abs(at60.X - at144.X), 0, 2.5);   // only the sampling instant differs
    }

    [Fact]
    public void Kick_wobbles_and_returns_to_rest()
    {
        var (x, peak, _) = Run(1, 1, 0.36, 0.42, 3, v0: 1.15);
        Assert.InRange(peak, 1.02, 1.12);
        Assert.InRange(x, 0.999, 1.001);
    }

    [Fact]
    public void Network_kind_from_interface_type()
    {
        Assert.Equal(DeviceEvents.NetKind.WiFi, DeviceEvents.KindOf(71));
        Assert.Equal(DeviceEvents.NetKind.Ethernet, DeviceEvents.KindOf(6));
        Assert.Equal(DeviceEvents.NetKind.Other, DeviceEvents.KindOf(243));
    }

    [Theory]
    [InlineData("WH-1000XM4", "audio")]
    [InlineData("Galaxy Buds2 Pro", "audio")]
    [InlineData("MX Master 3S Mouse", "input")]
    [InlineData("Xbox Wireless Controller", "input")]
    [InlineData("Pixel 8", "phone")]
    [InlineData("Unknown thing", "")]
    public void Bluetooth_kind_from_name(string name, string kind) => Assert.Equal(kind, DeviceEvents.BtKind(name, null));

    [Fact]
    public void Bluetooth_class_of_device_wins_over_the_name()
    {
        var props = new Dictionary<string, object> { ["System.Devices.Aep.Bluetooth.Cod.Major"] = (byte)4 };
        Assert.Equal("audio", DeviceEvents.BtKind("Car", props));
    }

    private static readonly double R = WinOrbit.Island.IslandWindow.Shape.Response, CloseR = WinOrbit.Island.IslandWindow.Shape.CloseResponse;
    private static readonly double Open = WinOrbit.Island.IslandWindow.Shape.Open, Close = WinOrbit.Island.IslandWindow.Shape.Close;

    [Fact]
    public void Collapse_spring_never_visibly_dips_below_the_capsule()
    {
        // From the open panel back to 38 px the height may not dip visibly (a dip squeezed the clock), but must not
        // crawl either: within half a pixel after 0.45 s.
        var (x, _, min) = Run(290, 38, CloseR, Close, 2);
        Assert.True(min >= 37.5, $"dipped to {min}");
        Assert.InRange(x, 37.9, 38.1);
        var (soon, _, _) = Run(290, 38, CloseR, Close, 0.45);
        Assert.InRange(soon, 37.5, 38.5);
    }

    [Fact]
    public void Card_grows_with_a_small_overshoot_and_no_long_creep()
    {
        // Capsule 220 px to a 300 px card: at most ~2 % past the target, and within half a pixel after 0.6 s.
        var (_, peak, _) = Run(220, 300, R, Open, 2);
        Assert.InRange(peak, 300.5, 302);
        var (soon, _, _) = Run(220, 300, R, Open, 0.6);
        Assert.InRange(soon, 299.5, 300.5);
    }

    [Fact]
    public void Calm_motion_opens_and_closes_without_a_visible_bounce_and_still_settles_promptly()
    {
        var calm = WinOrbit.Island.IslandFeel.Calm;
        // Capsule (38 px) to the open panel (290 px): under half a pixel past it, and there within half a pixel by 0.8 s.
        var open = Run(38, 290, calm.MorphResponse, calm.MorphDamping, 2);
        Assert.True(open.Peak < 290.5, $"panel overshot to {open.Peak}");
        Assert.InRange(Run(38, 290, calm.MorphResponse, calm.MorphDamping, 0.8).X, 289.5, 290.5);
        // A card: 220 → 300 px, no visible overshoot, settled by 0.7 s.
        Assert.True(Run(220, 300, calm.OpenResponse, calm.OpenDamping, 2).Peak < 300.3);
        Assert.InRange(Run(220, 300, calm.OpenResponse, calm.OpenDamping, 0.7).X, 299.5, 300.5);
        // Drawing back in never dips below the capsule and lands by 0.6 s.
        var close = Run(290, 38, calm.CloseResponse, calm.CloseDamping, 2);
        Assert.True(close.Min >= 37.8, $"dipped to {close.Min}");
        Assert.InRange(Run(290, 38, calm.CloseResponse, calm.CloseDamping, 0.6).X, 37.5, 38.5);
        // Fitting the capsule to new content (a wider title): no overshoot you could see.
        Assert.True(Run(140, 260, calm.FitResponse, calm.FitDamping, 2).Peak < 260.2);
    }

    [Fact]
    public void Lively_keeps_its_springy_open_and_calm_is_gentler_everywhere()
    {
        var lively = WinOrbit.Island.IslandFeel.Lively;
        var calm = WinOrbit.Island.IslandFeel.Calm;
        Assert.True(Run(38, 290, lively.MorphResponse, lively.MorphDamping, 2).Peak > 291.5);   // the 2.0 bubble-pop
        Assert.True(calm.MorphDamping > lively.MorphDamping && calm.OpenDamping > lively.OpenDamping && calm.FitDamping > lively.FitDamping);
        Assert.True(calm.Droplet < lively.Droplet);
        // Content: Lively pops from the caller's scale; Calm barely grows and comes into focus instead.
        Assert.Equal(0.88, lively.PopFrom(0.88), 6);
        Assert.InRange(calm.PopFrom(0.88), 0.96, 0.99);
        Assert.True(calm.FocusBlur > 0 && calm.ContentDelayMs > 0 && calm.CompactDelayMs > calm.ContentDelayMs);
        Assert.Equal(0, lively.FocusBlur);
    }

    [Fact]
    public void A_livelier_theme_moves_quicker_and_a_calmer_one_slower_within_limits()
    {
        // "Animation intensity: how lively transitions feel". It used to stretch time the wrong way round
        // (150 % took 1.5× as long), so a theme set to lively crawled.
        Assert.Equal(1, Motion.TimeScaleFor(1), 6);
        Assert.True(Motion.TimeScaleFor(1.5) < 1);
        Assert.True(Motion.TimeScaleFor(0.5) > 1);
        var last = double.MaxValue;
        for (var i = 0.05; i <= 1.6; i += 0.05)
        {
            var k = Motion.TimeScaleFor(i);
            Assert.InRange(k, 0.75, 1.35);
            Assert.True(k <= last, $"pace went the wrong way at {i}");
            last = k;
        }
        Assert.Equal(1, Motion.TimeScaleFor(0), 6);   // 0 is "animation off": nothing runs, and the scale stays neutral
    }

    [Theory]
    [InlineData("Calm", "Calm")]
    [InlineData("Lively", "Lively")]
    [InlineData("lively", "Lively")]
    [InlineData("", "Calm")]
    [InlineData(null, "Calm")]
    [InlineData("Bouncy", "Calm")]
    public void Motion_setting_picks_a_feel_and_anything_unknown_is_calm(string? setting, string expected) =>
        Assert.Equal(expected, WinOrbit.Island.IslandFeel.For(setting).Name);

    [Fact]
    public void Island_shapes_set_the_right_corners()
    {
        Assert.Equal(new System.Windows.CornerRadius(19), WinOrbit.Island.IslandWindow.ShapeCorners("Capsule", 19));
        var notch = WinOrbit.Island.IslandWindow.ShapeCorners("Notch", 30);
        Assert.Equal(0, notch.TopLeft); Assert.Equal(0, notch.TopRight); Assert.True(notch.BottomLeft > 0);
        var drop = WinOrbit.Island.IslandWindow.ShapeCorners("Drop", 30);
        Assert.True(drop.TopLeft < drop.BottomLeft);
        var square = WinOrbit.Island.IslandWindow.ShapeCorners("Square", 19);
        Assert.True(square.TopLeft is >= 5 and < 19);
        Assert.Equal(WinOrbit.Island.IslandWindow.ShapeCorners("Capsule", 12), WinOrbit.Island.IslandWindow.ShapeCorners("unknown", 12));
    }

    [Theory]
    [InlineData("9:30 Stand-up", 9, 30, "Stand-up")]
    [InlineData("14:30 Dentist", 14, 30, "Dentist")]
    [InlineData("7pm Dinner with Sam", 19, 0, "Dinner with Sam")]
    [InlineData("9.15am Gym", 9, 15, "Gym")]
    [InlineData("12am Midnight call", 0, 0, "Midnight call")]
    [InlineData("12 PM Lunch", 12, 0, "Lunch")]
    public void Calendar_reads_a_time_in_front_of_the_title(string text, int hour, int minute, string title)
    {
        var (time, parsed) = WinOrbit.Island.IslandWindow.ParseEvent(text);
        Assert.Equal(new TimeSpan(hour, minute, 0), time);
        Assert.Equal(title, parsed);
    }

    [Theory]
    [InlineData("Bins out")]
    [InlineData("3 books to return")]   // a bare number isn't a time
    [InlineData("25:00 Nope")]
    [InlineData("13pm Nope")]
    public void Calendar_keeps_text_without_a_time_as_an_all_day_title(string text)
    {
        var (time, title) = WinOrbit.Island.IslandWindow.ParseEvent(text);
        Assert.Null(time);
        Assert.Equal(text, title);
    }

    [Fact]
    public void Calendar_orders_a_day_and_times_its_reminders()
    {
        var day = new DateTime(2026, 11, 18);
        var all = new List<WinOrbit.Core.CalendarEvent>
        {
            new() { Date = day, Time = new TimeSpan(19, 0, 0), Title = "Dinner" },
            new() { Date = day, Title = "Bins out" },
            new() { Date = day, Time = new TimeSpan(9, 30, 0), Title = "Stand-up" },
            new() { Date = day.AddDays(1), Time = new TimeSpan(8, 0, 0), Title = "Tomorrow" },
        };
        Assert.Equal(new[] { "Bins out", "Stand-up", "Dinner" }, WinOrbit.Island.IslandWindow.EventsOn(all, day).Select(e => e.Title));

        var dinner = all[0];
        var due = (Func<DateTime, string?>)(now => WinOrbit.Island.IslandWindow.ReminderDue(dinner, now));
        Assert.Null(due(day.AddHours(18).AddMinutes(30)));               // 30 minutes early: nothing yet
        Assert.Equal("soon", due(day.AddHours(18).AddMinutes(50)));      // 10 minutes before
        Assert.Equal("now", due(day.AddHours(19)));                       // on the minute
        Assert.Equal("now", due(day.AddHours(19).AddMinutes(4)));         // island was busy: still shown
        Assert.Null(due(day.AddHours(19).AddMinutes(6)));                 // too late to be useful
        Assert.Null(WinOrbit.Island.IslandWindow.ReminderDue(all[1], day.AddHours(9)));   // all-day events don't pop up
    }

    [Fact]
    public void Notch_and_drop_face_whichever_edge_the_island_is_on()
    {
        System.Windows.CornerRadius C(string shape, string edge) => WinOrbit.Island.IslandWindow.ShapeCorners(shape, 20, edge);
        var bottom = C("Notch", "Bottom");
        Assert.Equal(0, bottom.BottomLeft); Assert.Equal(0, bottom.BottomRight); Assert.True(bottom.TopLeft > 0 && bottom.TopRight > 0);
        var left = C("Notch", "Left");
        Assert.Equal(0, left.TopLeft); Assert.Equal(0, left.BottomLeft); Assert.True(left.TopRight > 0 && left.BottomRight > 0);
        var right = C("Notch", "Right");
        Assert.Equal(0, right.TopRight); Assert.Equal(0, right.BottomRight); Assert.True(right.TopLeft > 0 && right.BottomLeft > 0);
        var drop = C("Drop", "Bottom");
        Assert.True(drop.BottomLeft < drop.TopLeft);              // tight at the edge, round away from it
        Assert.Equal(C("Capsule", "Top"), C("Capsule", "Left"));  // symmetric shapes don't change
    }

    [Fact]
    public void Island_window_sits_on_its_edge_clear_of_the_taskbar()
    {
        var b = new WinOrbit.Interop.Native.RECT { Left = 0, Top = 0, Right = 1920, Bottom = 1080 };
        var work = new WinOrbit.Interop.Native.RECT { Left = 0, Top = 0, Right = 1920, Bottom = 1032 };   // 48 px taskbar
        (int X, int Y) Spot(string edge, double along, double away, bool flush = false) =>
            WinOrbit.Island.IslandWindow.WindowSpot(edge, (along, away), flush, b, work, 1.0, 560, 420);

        Assert.Equal((680, 10), Spot("Top", 0, 10));
        Assert.Equal((680, 1032 - 420 - 10), Spot("Bottom", 0, 10));    // above the taskbar
        Assert.Equal((680, 1032 - 420), Spot("Bottom", 0, 10, flush: true));
        Assert.Equal((10, 330), Spot("Left", 0, 10));
        Assert.Equal((1920 - 560 - 10, 330 + 100), Spot("Right", 100, 10)); // along a side is up/down
        Assert.Equal(680 + 900, Spot("Top", 5000, 0).X);                   // never pushed off the screen
    }

    [Fact]
    public void Dragging_to_a_screen_edge_picks_that_edge()
    {
        var b = new WinOrbit.Interop.Native.RECT { Left = 0, Top = 0, Right = 1920, Bottom = 1080 };
        string? Near(double x, double y) => WinOrbit.Island.IslandWindow.EdgeNear(new System.Windows.Point(x, y), b, 70);
        Assert.Equal("Top", Near(960, 20));
        Assert.Equal("Bottom", Near(960, 1070));
        Assert.Equal("Left", Near(15, 500));
        Assert.Equal("Right", Near(1900, 500));
        Assert.Null(Near(960, 500));   // in the middle of the screen: no edge, just moving away from the current one
        // In a corner it has to leave its own edge first, so it can't flicker between two edges.
        double From(string edge, double x, double y) => WinOrbit.Island.IslandWindow.EdgeDistance(new System.Windows.Point(x, y), b, edge);
        Assert.Equal(20, From("Top", 15, 20));
        Assert.Equal(15, From("Left", 15, 20));
        Assert.Equal(10, From("Bottom", 960, 1070));
        Assert.Equal(20, From("Right", 1900, 500));
    }

    [Theory]
    [InlineData(@"C:\Pics\Screenshots\Screenshot 2026-11-18 231500.png", true)]
    [InlineData(@"C:\Pics\Screenshots\shot.JPG", true)]
    [InlineData(@"C:\Pics\Screenshots\clip.jpeg", true)]
    [InlineData(@"C:\Pics\Screenshots\~tmp1234.png", false)]
    [InlineData(@"C:\Pics\Screenshots\.thumb.png", false)]
    [InlineData(@"C:\Pics\Screenshots\desktop.ini", false)]
    [InlineData(@"C:\Pics\Screenshots\recording.mp4", false)]
    public void Screenshot_watcher_only_counts_finished_pictures(string path, bool expected)
        => Assert.Equal(expected, ScreenshotWatcher.IsScreenshot(path));

    [Theory]
    [InlineData(@"C:\Downloads\report.pdf", true)]
    [InlineData(@"C:\Downloads\photo.JPG", true)]
    [InlineData(@"C:\Downloads\archive.zip", true)]
    [InlineData(@"C:\Downloads\setup.exe", false)]
    [InlineData(@"C:\Downloads\Setup.MSI", false)]
    [InlineData(@"C:\Downloads\run.ps1", false)]
    [InlineData(@"C:\Downloads\invoice.pdf.js", false)]
    [InlineData(@"C:\Downloads\link.lnk", false)]
    [InlineData(@"C:\Downloads\disk.iso", false)]
    [InlineData(@"C:\Downloads\noextension", false)]
    public void A_click_never_runs_a_downloaded_program(string path, bool opens)
        => Assert.Equal(opens, WinOrbit.Island.IslandWindow.SafeToOpen(path));

    private static WeatherReport Forecast(int nowCode, params (int Code, int Chance)[] hours)
    {
        var r = new WeatherReport { Code = nowCode };
        var t = DateTime.Today.AddHours(14);
        foreach (var (code, chance) in hours) { r.Hours.Add(new WeatherHour(t, 12, code, true, chance)); t = t.AddHours(1); }
        return r;
    }

    [Fact]
    public void Rain_soon_is_announced_only_when_it_is_dry_now()
    {
        // Dry now, showers next hour: about 40 minutes away at 14:20.
        var soon = RainAlerts.Soon(Forecast(2, (2, 10), (80, 70), (61, 80)), 20);
        Assert.NotNull(soon);
        Assert.Equal(40, soon!.Value.Minutes);
        Assert.Equal(70, soon.Value.Chance);
        Assert.Equal("Showers", soon.Value.What);

        // Two hours out still counts; a high chance with a dry code reads as "Rain".
        var later = RainAlerts.Soon(Forecast(3, (3, 20), (3, 30), (3, 85)), 0);
        Assert.Equal((120, 85, "Rain"), later!.Value);

        Assert.Null(RainAlerts.Soon(Forecast(61, (61, 90), (61, 90)), 0));          // raining already
        Assert.Null(RainAlerts.Soon(Forecast(2, (2, 75), (61, 90)), 0));            // as good as raining this hour
        Assert.Null(RainAlerts.Soon(Forecast(2, (2, 0), (3, 30), (51, 20)), 0));    // drizzle at 20 %: not worth a card
        Assert.Null(RainAlerts.Soon(Forecast(2, (2, 0), (2, 0), (2, 0), (61, 90)), 0)); // three hours away: too early
        Assert.Null(RainAlerts.Soon(Forecast(0), 0));                                // no hourly data
    }

    [Fact]
    public void A_forecast_from_before_the_hour_does_not_make_the_rain_late()
    {
        // Fetched at 14:45, read at 15:15: rain at 16:00 is 45 minutes away, not 105.
        Assert.Equal(45, RainAlerts.Soon(Forecast(2, (2, 10), (2, 10), (61, 80)), 75)!.Value.Minutes);
        Assert.Null(RainAlerts.Soon(Forecast(2, (2, 10), (61, 80), (2, 10)), 75));   // that hour has begun
    }

    [Theory]
    [InlineData("settings.json", true)]
    [InlineData("data.json", true)]
    [InlineData(@"themes\Midnight.json", true)]
    [InlineData("profiles/Study.json", true)]
    [InlineData(@"backups\tweaks.json", false)]
    [InlineData("backups/nightlight.json", false)]
    [InlineData(@"logs\winorbit.json", false)]
    [InlineData("readme.txt", false)]
    public void Backups_never_carry_the_windows_tweak_originals(string path, bool included)
        => Assert.Equal(included, WinOrbit.Core.DataBackup.Includes(path));

    [Theory]
    [InlineData(0x04090409L, "00000409")]   // English (US), US keys
    [InlineData(0x08090409L, "00000809")]   // English (US) language with the UK layout
    [InlineData(0x04450445L, "00000445")]   // Bangla (India)
    [InlineData(0xE0010411L, "E0010411")]   // Japanese IME
    [InlineData(0xF0020409L, null)]         // a variant named by Layout Id (US-International and others)
    public void Keyboard_layout_handles_map_to_their_registry_key(long hkl, string? klid)
        => Assert.Equal(klid, KeyboardLanguage.Klid(hkl));

    [Fact]
    public void Keyboard_language_reads_as_a_short_code_and_a_name()
    {
        var (code, language, _) = KeyboardLanguage.Describe(0x04090409L);
        Assert.Equal("EN", code);
        Assert.False(string.IsNullOrWhiteSpace(language));
        Assert.Equal("FR", KeyboardLanguage.Describe(0x040C040CL).Code);
        Assert.Equal("BN", KeyboardLanguage.Describe(0x08450845L).Code);
    }

    [Fact]
    public void Output_devices_list_the_default_first_and_split_their_names()
    {
        var list = AudioDevices.Order(new[]
        {
            new AudioDevices.Device("b", "Speakers (Realtek(R) Audio)", false),
            new AudioDevices.Device("c", "Headphones (WH-1000XM4)", true),
            new AudioDevices.Device("a", "LG TV (NVIDIA High Definition Audio)", false),
        });
        Assert.Equal(new[] { "c", "a", "b" }, list.Select(d => d.Id).ToArray());
        Assert.Equal(("Speakers", "Realtek(R) Audio"), AudioDevices.Split("Speakers (Realtek(R) Audio)"));
        Assert.Equal(("Digital Output", ""), AudioDevices.Split("Digital Output"));
        Assert.Equal("", WinOrbit.Island.IslandWindow.DeviceGlyph("Headphones (WH-1000XM4)"));
        Assert.Equal("", WinOrbit.Island.IslandWindow.DeviceGlyph("LG TV (NVIDIA High Definition Audio)"));
        Assert.Equal("", WinOrbit.Island.IslandWindow.DeviceGlyph("Speakers (Realtek(R) Audio)"));
    }

    [Fact]
    public void Microphones_put_the_one_for_calls_second_and_show_what_they_are()
    {
        var list = AudioDevices.Order([new("a", "Microphone (Realtek(R) Audio)", false), new("b", "Headset (WH-1000XM4 Hands-Free)", false, true), new("c", "Microphone (HD Pro Webcam C920)", true)]);
        Assert.Equal(["c", "b", "a"], list.Select(d => d.Id));
        string[] glyphs = [.. list.Select(d => WinOrbit.Island.IslandWindow.MicrophoneGlyph(d.Name))];
        Assert.Equal(["\uE714", "\uE7F6", "\uE720"], glyphs);
    }

    [Theory]
    [InlineData(true, false, false, true)]     // muted: the next one is muted too, before it is taken
    [InlineData(true, true, false, null)]
    [InlineData(true, true, true, null)]
    [InlineData(false, true, true, false)]     // muted here a while ago, and you can be heard now: so it can
    [InlineData(false, true, false, null)]     // you muted it yourself, somewhere else
    [InlineData(false, false, false, null)]
    public void A_mute_goes_along_to_the_next_microphone(bool quiet, bool muted, bool mutedHere, bool? turn) => Assert.Equal(turn, Audio.TurnFor(quiet, muted, mutedHere));

    [Fact]
    public void Rain_soon_title_reads_naturally()
    {
        Assert.Equal("Rain any minute now", RainAlerts.Title(5, "Rain"));
        Assert.Equal("Showers in about 40 min", RainAlerts.Title(38, "Showers"));
        Assert.Equal("Snow in about an hour", RainAlerts.Title(60, "Snow"));
        Assert.Equal("Rain in under two hours", RainAlerts.Title(110, "Rain"));
        Assert.True(RainAlerts.IsWet(95) && RainAlerts.IsWet(73) && !RainAlerts.IsWet(3) && !RainAlerts.IsWet(45));
    }

    [Fact]
    public void Volume_mixer_groups_sessions_by_app()
    {
        AppVolume.Session S(string proc, string? name, double vol, bool muted, int state, bool system = false) => new(proc, name, null, vol, muted, state, system);
        var apps = AppVolume.Group(new[]
        {
            S("chrome", "Google Chrome", 0.5, false, 0),   // a quiet tab
            S("chrome", null, 0.8, false, 1),              // a playing tab
            S("", null, 1, false, 0, system: true),
            S("Discord", "Discord", 0.3, true, 0),
            S("spotify", "Spotify", 0.9, false, 2),        // expired: gone
            S("", null, 1, false, 1),                      // no process: dropped
        });
        Assert.Equal(new[] { "chrome", "Discord", "system" }, apps.Select(a => a.Key));   // playing first, System sounds last
        var chrome = apps[0];
        Assert.Equal("Google Chrome", chrome.Name);
        Assert.True(chrome.Active);
        Assert.Equal(0.8, chrome.Volume);
        Assert.True(apps[1].Muted);
        Assert.Equal("System sounds", apps[2].Name);
    }

    [Fact]
    public void Island_hides_for_fullscreen_and_chosen_apps_but_not_kept_ones()
    {
        var s = new WinOrbit.Core.IslandSettings { ShowOverFullscreenApps = { "POWERPNT.EXE" }, HideForApps = { "obs64" } };
        bool Hide(string app, bool full, bool front = true) => WinOrbit.Island.IslandWindow.ShouldHide(s, app, full, front);

        Assert.True(Hide("chrome", full: true));                 // any fullscreen app
        Assert.False(Hide("chrome", full: false));               // a normal window: stays
        Assert.False(Hide("powerpnt", full: true));              // kept over fullscreen (case and .exe don't matter)
        Assert.True(Hide("OBS64", full: false));                 // always hidden for, even windowed
        Assert.False(Hide("obs64", full: false, front: false));  // …but only while it's in front on the island's screen
        s.HideInFullscreen = false;
        Assert.False(Hide("chrome", full: true));                // fullscreen hiding off
        Assert.True(Hide("obs64", full: true));                  // the always-hide list still applies
        Assert.False(Hide("", full: false));
    }

    [Fact]
    public void Weather_skies_differ_by_condition_and_time_of_day()
    {
        var clearDay = WinOrbit.Island.IslandWindow.SkyColors(0, true);
        Assert.NotEqual(clearDay, WinOrbit.Island.IslandWindow.SkyColors(0, false));
        Assert.NotEqual(clearDay, WinOrbit.Island.IslandWindow.SkyColors(61, true));
        Assert.NotEqual(WinOrbit.Island.IslandWindow.SkyColors(61, true), WinOrbit.Island.IslandWindow.SkyColors(95, true));
        Assert.Equal("Clear", WinOrbit.Services.WeatherService.Describe(0, false).Text);
        Assert.Equal(WinOrbit.Design.LineIcons.Moon, WinOrbit.Services.WeatherService.Describe(0, false).Icon);
        Assert.Equal(WinOrbit.Design.LineIcons.Rain, WinOrbit.Services.WeatherService.Describe(61, false).Icon);
    }

    [Fact]
    public void Render_check_tells_a_blank_window_from_a_drawn_one()
    {
        int w = 64, h = 48;
        var flat = new byte[w * h * 4];
        for (var i = 0; i < flat.Length; i += 4) { flat[i] = 0x36; flat[i + 1] = 0x36; flat[i + 2] = 0x36; }
        Assert.True(WinOrbit.Design.RenderGuard.IsFlat(flat, w, h));
        var drawn = (byte[])flat.Clone();
        for (var i = 0; i < drawn.Length; i += 4 * 7) drawn[i] = (byte)(i % 251);
        Assert.False(WinOrbit.Design.RenderGuard.IsFlat(drawn, w, h));
    }

    [Fact]
    public void Update_check_compares_versions_from_the_version_file()
    {
        Assert.Equal(new Version(1, 3, 0), WinOrbit.Services.Updates.Parse("1.3.0\n"));
        Assert.Equal(new Version(1, 3), WinOrbit.Services.Updates.Parse(" v1.3 "));
        Assert.Null(WinOrbit.Services.Updates.Parse("<html>404</html>"));
        Assert.Null(WinOrbit.Services.Updates.Parse(""));
        var current = new Version(1, 2, 0, 0);
        Assert.True(WinOrbit.Services.Updates.IsNewer(new Version(1, 3), current));
        Assert.True(WinOrbit.Services.Updates.IsNewer(new Version(1, 2, 1), current));
        Assert.False(WinOrbit.Services.Updates.IsNewer(new Version(1, 2, 0), current));
        Assert.False(WinOrbit.Services.Updates.IsNewer(new Version(1, 1, 9), current));
        Assert.Equal("WinOrbit 1.3.0 is available (you have 1.2.0).", WinOrbit.Services.Updates.Message(new Version(1, 3), current));
        Assert.Equal("You have the latest version (1.2.0).", WinOrbit.Services.Updates.Message(new Version(1, 2, 0), current));
        Assert.Equal("Couldn't read the latest version.", WinOrbit.Services.Updates.Message(null, current));
    }

    [Fact]
    public void Headphone_battery_takes_the_highest_valid_level()
    {
        Assert.Equal(80, WinOrbit.Services.DeviceEvents.Battery(new object?[] { null, (byte)80, (byte)60 }));
        Assert.Equal(55, WinOrbit.Services.DeviceEvents.Battery(new object?[] { 55u, "x", (byte)255 }));
        Assert.Null(WinOrbit.Services.DeviceEvents.Battery(new object?[] { null, (byte)200 }));
        Assert.Null(WinOrbit.Services.DeviceEvents.Battery(Array.Empty<object?>()));
        Assert.Equal("Connected · 80% battery", WinOrbit.Island.IslandWindow.BatteryLine(80));
        Assert.Equal("Connected · battery low, 15%", WinOrbit.Island.IslandWindow.BatteryLine(15));
    }

    [Fact]
    public void Display_paths_count_only_active_paths_to_an_available_monitor()
    {
        static WinOrbit.Interop.Native.DISPLAYCONFIG_PATH_INFO P(uint flags, int available) => new() { Flags = flags, TargetAvailable = available };
        Assert.Equal(16 + 20 + 36, System.Runtime.InteropServices.Marshal.SizeOf<WinOrbit.Interop.Native.DISPLAYCONFIG_PATH_INFO>());   // 72 bytes, as in wingdi.h
        Assert.Equal(64, System.Runtime.InteropServices.Marshal.SizeOf<WinOrbit.Interop.Native.DISPLAYCONFIG_MODE_INFO>());
        Assert.Equal(0, WinOrbit.Interop.Native.ShownTargets(Array.Empty<WinOrbit.Interop.Native.DISPLAYCONFIG_PATH_INFO>()));
        Assert.Equal(1, WinOrbit.Interop.Native.ShownTargets(new[] { P(1, 1), P(0, 1), P(1, 0) }));
        Assert.Equal(2, WinOrbit.Interop.Native.ShownTargets(new[] { P(1, 1), P(1, 1) }));
    }

    [Fact]
    public void Render_check_waits_while_the_screen_is_off_or_locked()
    {
        int[] one = { 0x3 }, none = Array.Empty<int>(), inactive = { 0x2 };
        Assert.True(WinOrbit.Services.PowerEvents.ScreenShowing(1, false, one));
        Assert.True(WinOrbit.Services.PowerEvents.ScreenShowing(2, false, one));       // dimmed still shows
        Assert.True(WinOrbit.Services.PowerEvents.ScreenShowing(null, false, one));    // not reported yet
        Assert.False(WinOrbit.Services.PowerEvents.ScreenShowing(0, false, one));
        Assert.False(WinOrbit.Services.PowerEvents.ScreenShowing(1, true, one));
        Assert.False(WinOrbit.Services.PowerEvents.ScreenShowing(1, false, none));     // monitor switched off (DisplayPort)
        Assert.False(WinOrbit.Services.PowerEvents.ScreenShowing(1, false, inactive));
        Assert.True(WinOrbit.Services.PowerEvents.ScreenShowing(1, false, new[] { 0x2, 0x3 }));
        // Drivers that list no monitors under the adapter: an active display path still counts.
        Assert.True(WinOrbit.Services.PowerEvents.ScreenShowing(1, false, none, 1));
        Assert.False(WinOrbit.Services.PowerEvents.ScreenShowing(1, false, none, 0));
        Assert.False(WinOrbit.Services.PowerEvents.ScreenShowing(1, false, none, -1));  // Windows couldn't say
        Assert.False(WinOrbit.Services.PowerEvents.ScreenShowing(0, false, none, 1));
        Assert.False(WinOrbit.Services.PowerEvents.ScreenShowing(1, true, none, 1));

        Assert.Equal(WinOrbit.Design.RenderGuard.Step.Wait, WinOrbit.Design.RenderGuard.Next(false, null, false, 2));
        Assert.Equal(WinOrbit.Design.RenderGuard.Step.KeepHardware, WinOrbit.Design.RenderGuard.Next(true, true, false, 0));
        Assert.Equal(WinOrbit.Design.RenderGuard.Step.KeepHardware, WinOrbit.Design.RenderGuard.Next(true, null, false, 0));
        Assert.Equal(WinOrbit.Design.RenderGuard.Step.KeepHardware, WinOrbit.Design.RenderGuard.Next(true, false, false, 2));
        Assert.Equal(WinOrbit.Design.RenderGuard.Step.Look, WinOrbit.Design.RenderGuard.Next(true, false, true, 0));
        Assert.Equal(WinOrbit.Design.RenderGuard.Step.NotShown, WinOrbit.Design.RenderGuard.Next(true, false, true, 1));
    }

    [Fact]
    public void Render_check_tells_an_undrawn_window_by_its_two_markers_reading_back_alike()
    {
        // Drawn: the two markers (#0B0D13 and #1B0D03) differ, even with a small colour shift on both.
        Assert.False(WinOrbit.Design.RenderGuard.MarkersMatch(0x0B, 0x0D, 0x13, 0x1B, 0x0D, 0x03));
        Assert.False(WinOrbit.Design.RenderGuard.MarkersMatch(0x10, 0x12, 0x17, 0x1E, 0x12, 0x09));
        // Not drawn: both show the same blurred backdrop or flat fill behind the window.
        Assert.True(WinOrbit.Design.RenderGuard.MarkersMatch(0x48, 0x48, 0x48, 0x48, 0x48, 0x48));
        Assert.True(WinOrbit.Design.RenderGuard.MarkersMatch(0x48, 0x47, 0x49, 0x49, 0x48, 0x48));
    }

    [Fact]
    public void Registry_watcher_wakes_on_a_write()
    {
        const string path = @"Software\WinOrbit.Tests\Watch";
        using var root = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(path);
        try
        {
            using var fired = new ManualResetEventSlim();
            using (var watcher = new RegistryWatcher(Microsoft.Win32.Registry.CurrentUser.OpenSubKey(path)!, () => fired.Set()))
            {
                root.SetValue("x", 1);
                Assert.True(fired.Wait(TimeSpan.FromSeconds(20)), "no change notification");
            }
        }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\WinOrbit.Tests", false); }
    }

    [Theory]
    [InlineData("Generic USB Hub", true)]
    [InlineData("USB Root Hub (USB 3.0)", true)]
    [InlineData("USB Composite Device", true)]
    [InlineData("SanDisk Ultra", false)]
    public void Generic_usb_parts_are_not_announced(string name, bool generic) => Assert.Equal(generic, DeviceEvents.IsGeneric(name));

    [Theory]
    [InlineData(false, "media", "controls", false)]
    [InlineData(true, "controls", "controls", true)]
    [InlineData(true, "media", "controls", false)]   // open on another tab: go there
    [InlineData(true, "media", null, true)]          // the island's own shortcut
    [InlineData(false, "media", null, false)]
    [InlineData(true, "media", "wallpaper", true)]   // a tab you don't keep
    public void A_tabs_shortcut_closes_only_from_its_tab(bool open, string on, string? wanted, bool closes) =>
        Assert.Equal(closes, IslandWindow.Closes(open, on, wanted, ["media", "controls"]));

    [Fact]
    public void A_key_decides_what_the_wheel_turns()
    {
        Assert.Equal(WheelAim.Volume, IslandWindow.AimOf(false, false));
        Assert.Equal(WheelAim.App, IslandWindow.AimOf(true, false));
        Assert.Equal(WheelAim.Brightness, IslandWindow.AimOf(false, true));
        Assert.Equal(WheelAim.Volume, IslandWindow.AimOf(true, true));
        Assert.Equal(55, IslandWindow.LightAfter(50, 120));
        Assert.Equal(48.75, IslandWindow.LightAfter(50, -30));   // a touchpad's small step
        Assert.Equal(0, IslandWindow.LightAfter(3, -120));
        Assert.Equal(100, IslandWindow.LightAfter(99, 1200));
    }

    [Fact]
    public void The_app_in_front_is_turned_or_else_the_one_that_plays()
    {
        static AppVolume.App App(string key, bool active, bool system = false) => new(key, key, null, 1, false, active, system);
        AppVolume.App[] apps = [App("spotify", true), App("chrome", false), App("system", true, true)];
        Assert.Equal("chrome", IslandWindow.InFront(apps, "Chrome")?.Key);
        Assert.Equal("spotify", IslandWindow.InFront(apps, "notepad")?.Key);
        Assert.Equal("spotify", IslandWindow.InFront(apps, "")?.Key);
        Assert.Null(IslandWindow.InFront(apps[1..], "notepad"));   // the system's own sounds are not an app
        Assert.Null(IslandWindow.InFront([], "chrome"));
        Assert.Equal("Spotify · 40", IslandWindow.AppLevel("Spotify", 0.4));
        Assert.Equal("Microsoft Visual… · 100", IslandWindow.AppLevel("Microsoft Visual Studio 2026", 1));
    }

    [Fact]
    public void The_volume_meter_shows_where_the_sound_goes()
    {
        Assert.Equal(Glyph.Volume, IslandWindow.VolumeGlyph(0.4, false, ""));   // one output: nothing to tell apart
        Assert.Equal(IslandWindow.DeviceGlyph("Headphones"), IslandWindow.VolumeGlyph(0.4, false, "Headphones (Realtek(R) Audio)"));
        Assert.Equal(IslandWindow.DeviceGlyph("Speakers"), IslandWindow.VolumeGlyph(1, false, "Speakers (Realtek(R) Audio)"));
        Assert.Equal(Glyph.Mute, IslandWindow.VolumeGlyph(0.4, true, "Headphones"));
        Assert.Equal(Glyph.Mute, IslandWindow.VolumeGlyph(0, false, "Headphones"));
    }

    [Fact]
    public void The_cable_is_not_announced_again_when_Wi_Fi_joins_beside_it()
    {
        var cable = (DeviceEvents.NetKind.Ethernet, "Network");
        var wifi = (DeviceEvents.NetKind.WiFi, "Home");
        Assert.False(DeviceEvents.CameUp(before: wifi, route: cable, now: cable));
        Assert.True(DeviceEvents.CameUp(before: cable, route: cable, now: wifi));   // the cable came out
        Assert.True(DeviceEvents.CameUp((DeviceEvents.NetKind.None, ""), (DeviceEvents.NetKind.None, ""), cable));
    }

    [Fact]
    public void A_quick_flip_back_is_still_news()
    {
        var recent = new Dictionary<string, DateTime>();
        var at = new DateTime(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc);
        Assert.False(DeviceEvents.Bounce(recent, "in", "out", 3, at));
        Assert.True(DeviceEvents.Bounce(recent, "in", "out", 3, at.AddSeconds(0.1)));   // a second interface of the same device
        Assert.False(DeviceEvents.Bounce(recent, "out", "in", 3, at.AddSeconds(1)));
        Assert.False(DeviceEvents.Bounce(recent, "in", "out", 3, at.AddSeconds(2)));
    }

    [Fact]
    public void An_old_picture_in_a_folder_that_comes_back_is_not_a_new_screenshot()
    {
        var folder = Directory.CreateTempSubdirectory("winorbit-test-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "desktop.ini"), "x");
            var picture = Path.Combine(folder, "shot.png");
            File.WriteAllText(picture, "x");
            Assert.Equal(picture, Assert.Single(ScreenshotWatcher.MadeIt(folder, DateTime.UtcNow)));
            Assert.Empty(ScreenshotWatcher.MadeIt(folder, DateTime.UtcNow.AddMinutes(3)));
        }
        finally { Directory.Delete(folder, true); }
    }
}
