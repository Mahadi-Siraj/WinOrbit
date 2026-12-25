using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Widgets;
using Xunit;

namespace WinOrbit.Tests;

[Collection(DataFolderTests.Name)]
public class AgendaTests
{
    private static readonly DateTime Now = new(2027, 2, 10, 14, 0, 0);    // a Wednesday

    private static CalendarEvent At(string title, int day, string? time = null, int travel = 0) =>
        new() { Id = title, Title = title, Date = Now.Date.AddDays(day), Time = time is null ? null : TimeSpan.Parse(time, System.Globalization.CultureInfo.InvariantCulture), TravelMinutes = travel };

    [Fact]
    public void What_is_over_goes_and_the_rest_is_in_order()
    {
        var t = AgendaWidget.Coming([At("Later", 3), At("Gym", 0, "18:00"), At("Over", 0, "13:45"), At("Begun", 0, "13:50"), At("Yesterday", -1), At("Birthday", 0)], Now, true);
        Assert.Equal(["Birthday", "Begun", "Gym", "Later"], t.Select(x => x.Title));
        Assert.Equal(["Gym"], t.Where(x => x.Next).Select(x => x.Title));    // the one to be on time for, not the all-day one
        Assert.Equal(["Begun"], t.Where(x => x.Now).Select(x => x.Title));
    }

    [Theory]
    [InlineData(0, "14:25", 0, "14:25", "Today", "in 25 min")]
    [InlineData(0, "16:00", 0, "16:00", "Today", "in 2 h")]
    [InlineData(0, "16:30", 0, "16:30", "Today", "in 2 h 30 min")]
    [InlineData(0, "16:30", 45, "16:30", "Today", "Leave by 15:45")]
    [InlineData(0, "14:20", 45, "14:20", "Today", "in 20 min")]          // too late to leave on time
    [InlineData(1, "09:00", 0, "09:00", "Tomorrow", "in 19 h")]
    [InlineData(1, "00:30", 0, "00:30", "Tomorrow", "in 11 h")]
    [InlineData(2, "09:00", 0, "09:00", "Friday", "in 2 days")]
    [InlineData(9, "09:00", 0, "09:00", "Fri 19 Feb", "in 9 days")]
    [InlineData(0, null, 0, "10 Feb", "Today", "All day")]
    [InlineData(9, null, 0, "19 Feb", "Friday", "in 9 days")]
    [InlineData(0, "14:00", 0, "Now", "14:00", "Just started")]
    [InlineData(0, "13:50", 0, "Now", "13:50", "10 min ago")]
    public void A_ticket_says_when(int day, string? time, int travel, string stub, string under, string when)
    {
        var t = Assert.Single(AgendaWidget.Coming([At("A", day, time, travel)], Now, true));
        Assert.Equal((stub, under, when), (t.Stub, t.Under, t.When));
    }

    [Theory]
    [InlineData(104, 5, 2)]
    [InlineData(280, 9, 5)]
    [InlineData(280, 1, 1)]
    [InlineData(20, 4, 1)]
    [InlineData(104, 0, 1)]
    public void As_many_tickets_as_fit(double height, int waiting, int count)
    {
        var (n, each) = AgendaWidget.Fit(height, waiting);
        Assert.Equal(count, n);
        Assert.InRange(each, 30, 58);
        if (height > 40) Assert.True(n * each + (n - 1) * 7 <= height + 0.01);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_two_halves_meet_and_keep_their_size(bool upright)
    {
        foreach (var after in new[] { false, true })
        {
            var g = AgendaWidget.Paper(120, 50, upright, after);
            Assert.Equal(new Rect(0, 0, 120, 50), g.Bounds);
            // The bite is out of the side where they meet; the other side's corner is round.
            Point bite = upright ? new(1, after ? 1 : 49) : new(after ? 1 : 119, 1), middle = new(60, 25);
            Assert.False(g.FillContains(bite));
            Assert.True(g.FillContains(middle));
        }
    }

    [Theory]
    [InlineData(336, 160)]
    [InlineData(336, 336)]
    [InlineData(160, 160)]
    [InlineData(150, 110)]
    public void It_draws_in_every_size_and_says_what_is_next(double width, double height) => SettingsDesk.Run(() =>
    {
        var events = Hub.Store.Data.Events;
        var kept = events.ToList();
        try
        {
            events.Clear();
            Assert.Equal("Agenda. Nothing planned", Name());
            events.Add(new() { Title = "Dentist", Date = DateTime.Today.AddDays(1), Time = TimeSpan.FromHours(9) });
            events.Add(new() { Title = "Trip", Date = DateTime.Today.AddDays(5) });
            Assert.StartsWith("Agenda. Dentist, Tomorrow " + Services.Fmt.Said(DateTime.Today.AddHours(9), Hub.Settings.General.Use24Hour), Name());
        }
        finally { events.Clear(); events.AddRange(kept); }

        string Name()
        {
            var w = new AgendaWidget(new WidgetInstance { Kind = "agenda", Width = width, Height = height });
            foreach (var key in new[] { "T.Text", "T.Text2", "T.Text3", "T.Accent", "T.OnAccent", "T.Input", "T.Stroke" }) w.Resources[key] = new SolidColorBrush(Colors.White);
            w.Start();
            w.Measure(new Size(width, height));
            w.Arrange(new Rect(0, 0, width, height));
            w.Stop();
            return AutomationProperties.GetName(w);
        }
    });
}
