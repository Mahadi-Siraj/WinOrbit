using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Launcher;
using WinOrbit.Services;
using WinOrbit.Widgets;
using Xunit;

namespace WinOrbit.Tests;

[Collection(DataFolderTests.Name)]
public class CountdownTests
{
    private static readonly DateTime Now = new(2027, 2, 10, 14, 0, 0);    // a Wednesday

    [Theory]
    [InlineData("Physics exam 12 June", "2027-06-12", "Physics exam")]
    [InlineData("12 june", "2027-06-12", "")]
    [InlineData("trip to Rome on 3 March 2028", "2028-03-03", "Trip to Rome")]
    [InlineData("Birthday 9 january", "2028-01-09", "Birthday")]
    [InlineData("friday", "2027-02-12", "")]
    [InlineData("launch 2027-05-09", "2027-05-09", "Launch")]
    [InlineData("christmas", "2027-12-25", "Christmas")]
    [InlineData("new year", "2028-01-01", "New Year")]
    [InlineData("eid al-adha", "2027-05-16", "Eid al-Adha")]
    [InlineData("eid", "2027-03-09", "Eid al-Fitr")]
    public void A_name_and_a_day_are_read(string typed, string day, string title) =>
        Assert.Equal((DateTime.Parse(day, CultureInfo.InvariantCulture), title), PlanCommand.NamedDay(typed, Now));

    [Theory]
    [InlineData("")]
    [InlineData("physics exam")]
    [InlineData("from 3 march to 9 march")]
    [InlineData("2026-01-01")]        // over
    [InlineData("exam 31 february")]
    [InlineData("2027-13-40")]
    public void Anything_else_is_no_day(string typed) => Assert.Null(PlanCommand.NamedDay(typed, Now));

    [Fact]
    public void The_launcher_counts_to_days_and_to_plans()
    {
        CalendarEvent[] plans = [new() { Date = new(2027, 1, 5), Title = "Maths exam" }, new() { Date = new(2027, 4, 2), Title = "Chemistry exam" }, new() { Date = new(2027, 3, 1), Title = "Exam trip" }];
        Assert.Equal(new DateTime(2027, 6, 12), DaysCommand.Read("days until 12 june", plans, Now)?.Date);
        Assert.Equal(new DateTime(2027, 2, 12), DaysCommand.Read("How many days until friday?", plans, Now)?.Date);
        Assert.Equal((new DateTime(2027, 3, 1), "Exam trip"), DaysCommand.Read("days until my exam", plans, Now));     // the next one, not the one that is over
        Assert.Null(DaysCommand.Read("days until zzz", plans, Now));
        Assert.Null(DaysCommand.Read("days gone", plans, Now));
        Assert.Null(DaysCommand.Read("countdown 90s", plans, Now));      // a timer
    }

    [Fact]
    public void A_yearly_day_moves_on_when_it_is_over()
    {
        DateTime D(int y, int m, int d) => new(y, m, d);
        Assert.Equal((D(2027, 1, 1), D(2027, 3, 1)), CountdownWidget.Span("2027-03-01", "2027-01-01", false, D(2027, 5, 1)));
        Assert.Equal((D(2027, 3, 1), D(2028, 3, 1)), CountdownWidget.Span("2027-03-01", "2027-01-01", true, D(2027, 5, 1)));
        Assert.Equal((D(2027, 1, 1), D(2027, 3, 1)), CountdownWidget.Span("2027-03-01", "2027-01-01", true, D(2027, 3, 1)));      // still its day
        Assert.Equal(D(2027, 2, 28), CountdownWidget.Span("2024-02-29", "", true, D(2026, 6, 1))?.To);
        Assert.Equal(D(2027, 5, 1), CountdownWidget.Span("2027-06-01", "gone wrong", false, D(2027, 5, 1))?.From);
        Assert.Null(CountdownWidget.Span("soon", "", true, D(2027, 5, 1)));
    }

    [Fact]
    public void Only_a_new_day_lights_the_field_again()
    {
        var o = new Dictionary<string, string>();
        CountdownWidget.Keep(o, "Exam", new(2027, 6, 1), new(2027, 2, 1));
        CountdownWidget.Keep(o, "Final exam", new(2027, 6, 1), new(2027, 3, 1));
        Assert.Equal(("Final exam", "2027-06-01", "2027-02-01"), (o["title"], o["date"], o["from"]));
        CountdownWidget.Keep(o, "Final exam", new(2027, 6, 8), new(2027, 3, 1));
        Assert.Equal("2027-03-01", o["from"]);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(30, 1)]
    [InlineData(200, 1)]
    [InlineData(366, 7)]
    [InlineData(20000, 0)]
    public void The_lights_always_fit(int days, int each)
    {
        foreach (var (w, h) in new[] { (160.0, 128.0), (128.0, 60.0), (304.0, 200.0), (20.0, 8.0) })
        {
            var lay = DayField.Lay(days, w, h);
            Assert.True(lay.Lights * lay.Each >= days);
            Assert.True(lay.Columns * lay.Step <= w + 0.01 && (lay.Lights + lay.Columns - 1) / lay.Columns * lay.Step <= h + 0.01);
            Assert.True(lay.Each == 1 || lay.Each % 7 == 0);
        }
        if (each > 0) Assert.Equal(each, DayField.Lay(days, 160, 128).Each);
    }

    [Theory]
    [InlineData(336, 160)]
    [InlineData(336, 336)]
    [InlineData(160, 160)]
    [InlineData(120, 110)]
    public void The_widget_says_how_long(double width, double height) => SettingsDesk.Run(() =>
    {
        var options = new Dictionary<string, string>();
        CountdownWidget.Keep(options, "Exam", DateTime.Today.AddDays(40), DateTime.Today.AddDays(-10));
        var w = new CountdownWidget(new WidgetInstance { Kind = "countdown", Width = width, Height = height, Options = options });
        foreach (var key in new[] { "T.Text", "T.Text2", "T.Text3", "T.Accent" }) w.Resources[key] = new SolidColorBrush(Colors.White);
        w.Start();
        w.Measure(new Size(width, height));
        w.Arrange(new Rect(0, 0, width, height));
        w.UpdateLayout();
        w.Stop();
        Assert.StartsWith("Countdown. Exam, 40 days, ", AutomationProperties.GetName(w));
        Assert.Equal(("Today", ""), CountdownWidget.Say(0));
        Assert.Equal(("3", "days ago"), CountdownWidget.Say(-3));
    });

    [Fact]
    public void A_shared_set_gives_away_no_plans_and_no_typed_city()
    {
        var set = new DesktopSet
        {
            Widgets =
            [
                new WidgetInstance { Kind = "countdown", Options = { ["title"] = "Exam", ["date"] = "2027-06-01", ["from"] = "2027-02-01", ["yearly"] = "1", ["style"] = "bare" } },
                new WidgetInstance { Kind = "worldclock", Options = { ["zones"] = "UTC;Tokyo Standard Time|Osaka;GMT Standard Time" } }
            ]
        };
        var given = DesktopSets.ForOthers(set);
        Assert.Equal(["style"], given.Widgets[0].Options.Keys);
        Assert.Equal("UTC;GMT Standard Time", given.Widgets[1].Options["zones"]);
        Assert.Equal(5, set.Widgets[0].Options.Count);     // your own stays whole
    }
}
