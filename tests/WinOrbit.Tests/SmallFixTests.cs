using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Island;
using WinOrbit.Launcher;
using WinOrbit.Rainmeter;
using Xunit;

namespace WinOrbit.Tests;

/// <summary>Small things that were wrong once and must stay right.</summary>
public class SmallFixTests
{
    [Theory]
    [InlineData("1,250*2", 2500)]
    [InlineData("1,234,567+1", 1234568)]
    [InlineData("1,234.5*2", 2469)]
    [InlineData("1,5*2", 3)]
    [InlineData("0,125*8", 1)]
    [InlineData("12,50+1", 13.5)]
    public void A_comma_is_for_thousands_or_for_decimals(string sum, double result)
    {
        Assert.True(Calculator.TryEvaluate(sum, out var r));
        Assert.Equal(result, r, 6);
    }

    [Theory]
    [InlineData("Tide", "Tide")]
    [InlineData("eclipse", "Eclipse")]
    [InlineData("7", "Liquid")]
    [InlineData(null, "Liquid")]
    [InlineData("something newer", "Liquid")]
    public void A_charging_style_is_kept_by_its_own_name(string? saved, string style) => Assert.Equal(style, ChargeScene.Named(saved).ToString());

    [Fact]
    public void Today_at_12_never_means_midnight()
    {
        var now = new DateTime(2026, 3, 10, 14, 0, 0);
        Assert.Null(ReminderCommand.Resolve("12", "today", true, now));
        Assert.Equal(now.Date.AddHours(12), ReminderCommand.Resolve("12", "today", true, now.AddHours(-3)));
        Assert.Equal(now.Date.AddHours(20), ReminderCommand.Resolve("8", "today", true, now));
    }

    [Fact]
    public void An_error_says_where_it_happened_and_the_same_one_again_is_counted()
    {
        Exception? thrown = null;
        try { Ini.Read("?"); } catch (Exception ex) { thrown = ex; }
        Assert.Equal(" (in Ini.Read)", Log.Where(thrown!));
        Assert.Equal("", Log.Where(new IOException()));
        var mark = "Counted " + Guid.NewGuid();
        for (var i = 0; i < 50; i++) Log.Error(mark);
        Log.Info("Then something else");
        Assert.Single(File.ReadLines(Path.Combine(Paths.Logs, "winorbit.log")), l => l.Contains(mark));
    }

    [Fact]
    public void Words_in_a_widget_are_noticed_before_it_goes()
    {
        var data = new UserData();
        data.Notes["a"] = "  ";
        data.Notes["b"] = "Milk";
        data.Tasks["c"] = [];
        data.Tasks["d"] = [new TaskItem { Text = "Call back" }];
        var widgets = new[] { "a", "b", "c", "d", "e", "f", "g", "h" }.Select(id => new WidgetInstance { Id = id }).ToList();
        widgets[5].Options["mine"] = "A quote of my own\tMe";
        widgets[6].Options["items"] = @"C:\Pictures\a.jpg";
        widgets[7].Options["style"] = "bare";
        Assert.Equal(["b", "d", "f", "g"], widgets.Where(data.HasWords).Select(w => w.Id));
    }

    [Fact]
    public void Letting_go_on_a_row_is_a_press_only_when_it_began_there() => WpfTest.Run(() =>
    {
        var press = new Press { Child = new TextBlock { Text = "Row" } };
        var times = 0;
        press.Pressed += () => times++;
        void Mouse(RoutedEvent what) => press.RaiseEvent(new MouseButtonEventArgs(InputManager.Current.PrimaryMouseDevice, 0, MouseButton.Left) { RoutedEvent = what });
        Mouse(UIElement.MouseLeftButtonUpEvent);
        Assert.Equal(0, times);
        Mouse(UIElement.MouseLeftButtonDownEvent);
        Mouse(UIElement.MouseLeftButtonUpEvent);
        Assert.Equal(1, times);
    });

    [Fact]
    public void Every_day_of_the_month_can_be_reached_and_is_named() => WpfTest.Run(() =>
    {
        var month = new MonthView();
        month.Select(new DateTime(2026, 3, 10));
        Assert.Empty(Days(month));                       // nobody listens: only a picture
        DateTime? chosen = null;
        month.DayClicked += d => chosen = d;
        month.Build();
        var days = Days(month);
        Assert.Equal(42, days.Count);
        var name = new DateTime(2026, 3, 17).ToString("D", System.Globalization.CultureInfo.CurrentCulture);
        var day = Assert.Single(days, d => System.Windows.Automation.AutomationProperties.GetName(d) == name);
        day.RaiseEvent(new MouseButtonEventArgs(InputManager.Current.PrimaryMouseDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
        day.RaiseEvent(new MouseButtonEventArgs(InputManager.Current.PrimaryMouseDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
        Assert.Equal(new DateTime(2026, 3, 17), chosen);
    });

    [Fact]
    public void The_clock_wakes_just_after_the_minute()
    {
        Assert.Equal(TimeSpan.FromMilliseconds(29_140), IslandWindow.UntilNextMinute(new DateTime(2026, 1, 1, 12, 0, 30, 900)));
        Assert.Equal(TimeSpan.FromMilliseconds(60_040), IslandWindow.UntilNextMinute(new DateTime(2026, 1, 1, 12, 0, 0, 0)));
    }

    private static List<Press> Days(MonthView month) => month.Children.OfType<Panel>().SelectMany(p => p.Children.OfType<Press>()).ToList();

    [Fact]
    public void Only_the_usual_shortcut_is_swapped_for_a_free_one()
    {
        var claimed = new List<string>();
        bool Claim(string s) { claimed.Add(s); return s == "B"; }
        Assert.Null(App.Fallback("Ctrl+Alt+P", "Alt+Space", ["A", "B"], Claim));
        Assert.Empty(claimed);   // asking would have registered it
        Assert.Equal("B", App.Fallback("Alt+Space", "Alt+Space", ["A", "B", "C"], Claim));
        Assert.Equal(["A", "B"], claimed);
    }
}
