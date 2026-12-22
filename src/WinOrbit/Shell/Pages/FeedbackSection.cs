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
    private static void Save()
    {
        Hub.Store.Save();
        Hub.Island.Feedback.Apply();
    }

    internal static Grid Switch() => Kit.ToggleRow("Screen glow", "Light sweeps around your display and springs back as the two sides meet. Reduced Motion keeps the light still.",
        Hub.Settings.Feedback.Glow, on =>
        {
            Hub.Settings.Feedback.Glow = on;
            Save();
            if (on) Hub.Island.Feedback.Pulse(GlowCue.Charging, preview: true);
        }, false, Glyph.Brightness);

    internal static Border Light()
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
            row.Children.Add(new TextBlock { Text = label });
            var button = Kit.Btn("Preview " + label, () =>
            {
                status.Text = Hub.Island.Feedback.Pulse(cue, preview: true) ? "" :
                    "Show the island and leave full screen, quiet mode, high contrast or capture to preview.";
            });
            button.Content = row;
            button.Margin = new Thickness(0, 0, 7, 7);
            tray.Children.Add(button);
        }
        samples.Children.Add(tray);
        samples.Children.Add(status);

        var groups = new StackPanel();
        groups.Children.Add(Kit.ToggleRow("Charging and battery", "Green at 100%. Warm light when unplugged below full, or when the battery drops through 20% or 10%.",
            f.Power, v => { f.Power = v; Save(); }, true, Glyph.Battery));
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

        return Kit.Group(Switch(),
            Kit.Row("Start from", "Choose the edge where the light begins. Island edge follows the island’s placement.",
                Kit.Combo(GlowWave.Origins, Math.Max(0, Array.IndexOf(GlowWave.Origins, f.Origin)), i =>
                {
                    f.Origin = GlowWave.Origins[i];
                    Hub.Store.Save();
                    if (f.Glow) Hub.Island.Feedback.Pulse(GlowCue.Charging, preview: true);
                }, 145)),
            Kit.SliderRow("Intensity", null, 10, 100, Math.Clamp(f.Strength, 10, 100), v => { f.Strength = (int)Math.Round(v); Hub.Store.Save(); },
                v => $"{v:0}%", step: 5),
            Kit.WideRow("Try a colour", "Previews work with screen glow off. In the launcher, try “glow music left”.", samples),
            new Expander { Header = "Choose events and checklist time", Content = groups });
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
            string title = wake ? "Welcome back" : "Startup message";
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
                    "Show and collapse the island, then leave full screen, quiet mode, high contrast or capture.";
            });
            AutomationProperties.SetName(preview, "Preview " + title);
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
