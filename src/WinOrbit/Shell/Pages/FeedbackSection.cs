using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Island;
using WinOrbit.Wallpaper;

namespace WinOrbit.Shell.Pages;

internal static class FeedbackSection
{
    private static readonly string NotNow = Lang.T("Show the island and leave full screen, quiet mode, high contrast or capture to preview.");
    private static readonly string NoGpu = Lang.T("The animations need a graphics card and are off in low memory mode.");

    private static void Save()
    {
        Hub.Store.Save();
        Hub.Island.Feedback.Apply();
    }

    internal static Grid Switch(Action? changed = null) => Kit.ToggleRow("Screen glow", "Light sweeps around your display and springs back as the two sides meet. Reduced Motion keeps the light still.",
        Hub.Settings.Feedback.Glow, on =>
        {
            Hub.Settings.Feedback.Glow = on;
            Save();
            changed?.Invoke();
            if (on) Hub.Island.Feedback.Pulse(GlowCue.Charging, preview: true);
        }, false, Glyph.Brightness);

    /// <summary>Everything about charging: on the island, on the screen, both or neither, and what the screen shows.</summary>
    /// <param name="refresh">To call when the screen glow changes: until it is chosen here, the screen follows that.</param>
    internal static Border Charging(out Action refresh)
    {
        var f = Hub.Settings.Feedback;
        var island = Hub.Settings.Island;
        var status = Ui.Text("", "Text.Caption", 12).With(t => t.TextWrapping = TextWrapping.Wrap);
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        void Try()
        {
            var shown = Hub.Island.Feedback.PreviewCharging();
            status.Text = f.ChargeOnScreen && !GlowEffect.Available ? NoGpu : shown ? "" : NotNow;
        }

        var tiles = new WrapPanel();
        var chosen = ChargeScene.Named(f.ChargeStyle);
        foreach (var (style, name, about) in ChargeScene.Styles)
            tiles.Children.Add(new ChargeTile(style, name, about, style == chosen, () =>
            {
                f.ChargeStyle = style.ToString();
                Hub.Store.Save();
            }, () => { if (f.ChargeOnScreen) Try(); }));

        Button preview = null!;
        void Enable() => preview.IsEnabled = f.ChargeOnScreen || island.BatteryAlerts;
        var onIsland = Kit.ToggleRow("Charging on the island", "The level on the Dynamic Island when you plug in or unplug, energy saver, and a warning at 20% and 10%.",
            island.BatteryAlerts, v => { island.BatteryAlerts = v; Hub.Store.Save(); Hub.Island.Apply(); Enable(); }, true, Glyph.Battery);
        var onScreen = Kit.ToggleRow("Charging on the screen", "An animation across the whole screen when you plug in and at 100%. With both on, the island stays a moment longer so you can still read the level.",
            f.ChargeOnScreen, v =>
            {
                if (v != f.ChargeOnScreen) { f.ChargeScreen = v; Save(); }
                Enable();
            }, true, Glyph.Monitor);
        preview = Kit.Btn("Plug in", Try, Glyph.Play, true);
        AutomationProperties.SetName(preview, Lang.T("Preview plugging in"));
        Enable();
        refresh = () => Kit.SwitchOf(onScreen).IsChecked = f.ChargeOnScreen;

        var tries = new StackPanel();
        tries.Children.Add(Kit.WrapButtons(preview, Kit.Btn("Low battery", () => Hub.Island.Demo("low")), Kit.Btn("Energy saver", () => Hub.Island.Demo("saver"))));
        tries.Children.Add(status);
        return Kit.Fold(Glyph.Battery, "Charging", "On the island, across the screen, or both. Five animations to choose from.", null, Kit.FoldState.Count,
            onIsland, onScreen,
            Kit.WideRow("Charging animation", "Point at one to see it move, click it to use it. They need a graphics card.", tiles),
            Kit.WideRow("Preview", null, tries));
    }

    /// <param name="changed">Called when the glow, or its light for charging, is switched.</param>
    internal static Border Light(Action? changed = null)
    {
        var f = Hub.Settings.Feedback;
        var status = Ui.Text("", "Text.Caption", 12).With(t => t.TextWrapping = TextWrapping.Wrap);
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        var samples = new StackPanel();
        var tray = Kit.WrapButtons();
        foreach (var (cue, label, _) in Launcher.GlowCommand.Choices)
        {
            var (hue, spread) = EdgeLight.Hues(cue, null);
            var fill = new LinearGradientBrush(ColorMath.FromHsl(hue - spread, 0.95, 0.58), ColorMath.FromHsl(hue + spread, 0.95, 0.68), 35);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new Border { Width = 13, Height = 13, CornerRadius = new CornerRadius(7), Background = fill, Margin = new Thickness(0, 0, 8, 0) });
            row.Children.Add(new TextBlock { Text = Lang.T(label) });
            var button = Kit.Btn(Lang.F($"Preview {Lang.T(label)}"), () =>
            {
                status.Text = Hub.Island.Feedback.Pulse(cue, preview: true) ? "" : NotNow;
            });
            button.Content = row;
            button.Margin = new Thickness(0, 0, 7, 7);
            tray.Children.Add(button);
        }
        samples.Children.Add(tray);
        samples.Children.Add(status);

        var groups = new StackPanel();
        groups.Children.Add(Kit.ToggleRow("Charging and battery", "Light round the edges when you plug in and at 100%, and a warm one when you unplug or drop to 20% or 10%.",
            f.Power, v => { f.Power = v; Save(); changed?.Invoke(); }, true, Glyph.Battery));
        groups.Children.Add(Kit.ToggleRow("Wi-Fi and Bluetooth", "Cool light on connection, warm on disconnect. Uses the island’s existing device alerts.",
            f.Connections, v => { f.Connections = v; Save(); }, true, Glyph.Wifi));
        groups.Children.Add(Kit.ToggleRow("Music", "A brief sweep when the playing track changes, using the cover colours when available.",
            f.Music, v => { f.Music = v; Save(); }, true, Glyph.Music));
        groups.Children.Add(Kit.ToggleRow("Tasks and AI", "Green for a finished task list or activity, amber when an agent needs you, rose for a reported error or a failed AI request.",
            f.Work, v => { f.Work = v; Save(); }, true, Glyph.Work));
        groups.Children.Add(Kit.ToggleRow("Reminders and timers", "Amber when a calendar reminder is due or a countdown ends. Green when a focus session or break ends.",
            f.Reminders, v => { f.Reminders = v; Save(); }, true, Glyph.Clock));
        var hour = Kit.Combo(Enumerable.Range(0, 24).Select(h => $"{h:00}:00"), Math.Clamp(f.CheckHour, 0, 23), h =>
        {
            f.CheckHour = h;
            Hub.Store.Save();
        }, 110);
        hour.IsEnabled = f.Checklist;
        groups.Children.Add(Kit.ToggleRow("Daily checklist", "Once a day, show amber light and the number of unfinished items in visible Tasks widgets. Task text stays private.",
            f.Checklist, v => { f.Checklist = v; hour.IsEnabled = v; Save(); }, true, Glyph.List));
        groups.Children.Add(Kit.Row("Check at", "If the PC is busy, locked or asleep then, the check waits for the first free moment that day.", hour));

        return Kit.Group(Switch(changed),
            Kit.Row("Start from", "Choose the edge where the light begins. Island edge follows the island’s placement.",
                Kit.Combo(GlowWave.Origins, Math.Max(0, Array.IndexOf(GlowWave.Origins, f.Origin)), i =>
                {
                    f.Origin = GlowWave.Origins[i];
                    Hub.Store.Save();
                    if (f.Glow) Hub.Island.Feedback.Pulse(GlowCue.Charging, preview: true);
                }, 145)),
            Kit.ToggleRow("Ripple", "Rings of light run out from the middle of the screen, like a drop hitting water. While Live glass shows the screen, it also bends what is behind it: that takes one full-size picture of the screen each time, kept in memory only until the ripple is gone.",
                f.Ripple, v =>
                {
                    f.Ripple = v;
                    Hub.Store.Save();
                    if (f.Glow) Hub.Island.Feedback.Pulse(GlowCue.Charging, preview: true);
                }),
            Kit.SliderRow("Intensity", null, 10, 100, Math.Clamp(f.Strength, 10, 100), v => { f.Strength = (int)Math.Round(v); Hub.Store.Save(); },
                v => $"{v:0}%", step: 5),
            Kit.WideRow("Try a colour", "Previews work with screen glow off. In the launcher, try “glow music left”.", samples),
            new Expander { Header = Lang.T("Choose events and checklist time"), Content = groups });
    }

    /// <summary>The master switch: on greets at both moments unless one is already chosen, off stops both.</summary>
    internal static void SetGreetings(FeedbackSettings f, bool on)
    {
        if (on && (f.OnStart || f.OnWake)) return;
        f.OnStart = f.OnWake = on;
    }

    internal static Border Greetings()
    {
        var f = Hub.Settings.Feedback;
        var notice = Ui.Text("", "Text.Caption", 12).With(t => t.TextWrapping = TextWrapping.Wrap);
        AutomationProperties.SetLiveSetting(notice, AutomationLiveSetting.Polite);
        UIElement Message(bool wake)
        {
            string title = wake ? Lang.T("Welcome back") : Lang.T("Startup message");
            var box = new TextBox { Width = 200, MaxLength = 48, Text = wake ? f.WakeText : f.StartText };
            AutomationProperties.SetName(box, title);
            box.TextChanged += (_, _) =>
            {
                if (wake) f.WakeText = box.Text;
                else f.StartText = box.Text;
                Hub.Store.Save();
            };
            var preview = Kit.Btn("Try it", () =>
            {
                notice.Text = Hub.Island.Feedback.Greet(wake, preview: true) ? "" :
                    Lang.T("Show and collapse the island, then leave full screen, quiet mode, high contrast or capture.");
            });
            AutomationProperties.SetName(preview, Lang.F($"Preview {title}"));
            return Kit.Row(title, wake ? "Leave blank for “Welcome back”." : "Leave blank for a greeting based on the time of day.", Kit.Buttons(box, preview));
        }
        Grid master = null!;
        void Changed()
        {
            Kit.SwitchOf(master).IsChecked = f.OnStart || f.OnWake;
            Save();
        }
        var start = Kit.ToggleRow("When WinOrbit starts", "For a greeting after sign-in or restart, also enable Start with Windows in Settings.",
            f.OnStart, v => { f.OnStart = v; Changed(); }, true, Glyph.Home);
        var wake = Kit.ToggleRow("After sleep or hibernation", "Waits for you to unlock the PC. Unlocking alone won’t trigger it.",
            f.OnWake, v => { f.OnWake = v; Changed(); }, true, Glyph.Moon);
        master = Kit.ToggleRow("Island greetings", "A short hello on the island when WinOrbit starts and after sleep. Your words stay on this PC.",
            f.OnStart || f.OnWake, on =>
            {
                SetGreetings(f, on);
                Kit.SwitchOf(start).IsChecked = f.OnStart;
                Kit.SwitchOf(wake).IsChecked = f.OnWake;
                Save();
            }, false, Glyph.Note);
        return Kit.Group(master, start, Message(false), wake, Message(true), notice);
    }
}
