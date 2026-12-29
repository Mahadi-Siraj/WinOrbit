using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Interop;
using WinOrbit.Launcher;
using WinOrbit.Services;
using WinOrbit.Shell.Pages;
using Xunit;

namespace WinOrbit.Tests;

/// <summary>What the review of everything since 2.0 found in the desktop sets, the settings window and the launcher.</summary>
public class ReviewFixTests
{
    [Fact]
    public void A_wheel_counts_whole_notches()
    {
        var wheel = new WheelSteps();
        Assert.Equal(1, wheel.Take(120));
        Assert.Equal(-2, wheel.Take(-240));
        Assert.Equal([0, 0, 0, 1, 0], new[] { 30, 30, 30, 30, 30 }.Select(d => wheel.Take(d)));   // a touchpad
        Assert.Equal(0, wheel.Take(-90));    // the other way starts afresh
        Assert.Equal(-1, wheel.Take(-30));
    }

    [Fact]
    public void A_window_is_covered_only_as_a_whole()
    {
        static Native.RECT R(int l, int t, int r, int b) => new() { Left = l, Top = t, Right = r, Bottom = b };
        var screen = R(0, 0, 1920, 1080);
        var work = R(0, 0, 1920, 1040);
        Assert.True(ScreenWindow.Covers(R(-8, -8, 1928, 1048), screen, work));   // maximised, with the taskbar left free
        Assert.False(ScreenWindow.Covers(R(0, 0, 960, 1040), screen, work));     // half the screen
        Assert.True(ScreenWindow.Covers(R(0, 0, 960, 1040), R(100, 100, 500, 500), work));
        Assert.False(ScreenWindow.Covers(R(1920, 0, 3840, 1040), screen, work)); // another screen
    }

    [Theory]
    [InlineData(ModifierKeys.Shift, Key.A, false)]
    [InlineData(ModifierKeys.Shift, Key.F9, true)]
    [InlineData(ModifierKeys.Control, Key.C, false)]
    [InlineData(ModifierKeys.Control, Key.Space, true)]
    [InlineData(ModifierKeys.Alt, Key.F4, false)]
    [InlineData(ModifierKeys.Alt, Key.Space, true)]
    [InlineData(ModifierKeys.Control | ModifierKeys.Shift, Key.C, true)]
    [InlineData(ModifierKeys.None, Key.F9, false)]
    public void A_shortcut_never_takes_a_key_every_program_needs(ModifierKeys mods, Key key, bool allowed) => Assert.Equal(allowed, SettingsPage.Allowed(mods, key));

    [Fact]
    public void The_shortcuts_WinOrbit_comes_with_are_allowed()
    {
        var g = new GeneralSettings();
        var all = typeof(GeneralSettings).GetProperties().Where(p => p.Name.StartsWith("Hotkey", StringComparison.Ordinal) && p.PropertyType == typeof(string)).Select(p => (string)p.GetValue(g)!).Where(v => v.Length > 0).ToList();
        Assert.NotEmpty(all);
        Assert.All(all, text =>
        {
            var parts = text.Split('+');
            var mods = parts[..^1].Aggregate(ModifierKeys.None, (m, p) => m | (p switch { "Ctrl" => ModifierKeys.Control, "Alt" => ModifierKeys.Alt, "Shift" => ModifierKeys.Shift, _ => ModifierKeys.Windows }));
            Assert.True(SettingsPage.Allowed(mods, (Key)new KeyConverter().ConvertFromInvariantString(parts[^1])!), text);
        });
    }

    [Fact]
    public void Drawing_a_page_again_keeps_the_keyboard_where_it_was() => WpfTest.Run(() =>
    {
        var panel = new StackPanel();
        void Draw() { panel.Children.Clear(); foreach (var name in new[] { "Up", "Remove", "Up", "Remove" }) panel.Children.Add(new Button { Content = name }); }
        Draw();
        var window = new Window { Content = panel, Width = 200, Height = 200, Left = -5000, Top = -5000, ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.None };
        window.Show();
        try
        {
            panel.Children[3].Focus();
            var focused = panel.IsKeyboardFocusWithin;   // a window that isn't active may not get the keyboard
            Kit.KeepFocus(panel, Draw);
            if (focused) Assert.Same(panel.Children[3], Keyboard.FocusedElement);
            Assert.Equal(4, panel.Children.Count);
        }
        finally { window.Close(); }
    });

    [Fact]
    public void Only_answers_that_were_copied_say_so() => SettingsDesk.Run(() =>
    {
        static LauncherItem First(string q) => LauncherIndex.Search(q, [])[0];
        Assert.True(First("12*7").Copies);
        Assert.True(First("10 km to mi").Copies);
        Assert.True(First("time in tokyo").Copies);
        Assert.False(First("timer 5 min").Copies);
        Assert.False(First("dentist tomorrow 3pm").Copies);
    });

    [Fact]
    public void The_log_never_repeats_what_an_error_says()
    {
        Assert.Equal("Win32Exception 2", Log.Kind(new System.ComponentModel.Win32Exception(2, "C:\\Users\\someone\\secret.docx")));
        Assert.DoesNotContain("secret", Log.Kind(new System.IO.FileNotFoundException("secret.docx", "secret.docx")));
        Assert.Equal("InvalidOperationException", Log.Kind(new InvalidOperationException("secret")));
    }

    [Fact]
    public void The_setup_goes_on_where_it_was() => SettingsDesk.Run(() =>
    {
        static List<string> Texts(DependencyObject of) => [.. WinOrbit.Shell.SettingsSearch.Walk(of).OfType<TextBlock>().Select(t => t.Text)];
        var first = new WelcomeFlow(() => null, () => { });
        Assert.Contains(Texts(first), t => t.Contains("STEP 1 OF", StringComparison.Ordinal));
        WinOrbit.Shell.SettingsSearch.Walk(first).OfType<Button>().First(b => AutomationProperties.GetName(b) == "Apply and continue").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Contains(Texts(first), t => t.Contains("STEP 2 OF", StringComparison.Ordinal));
        Assert.Contains(Texts(new WelcomeFlow(() => null, () => { })), t => t.Contains("STEP 2 OF", StringComparison.Ordinal));
    });
}
