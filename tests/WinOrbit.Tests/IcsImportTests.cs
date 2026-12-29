using WinOrbit.Core;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class IcsImportTests
{
    private static readonly DateTime Now = new(2026, 11, 18, 12, 0, 0);

    private static string Cal(params string[] events) =>
        "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Test//EN\r\n" + string.Join("", events) + "END:VCALENDAR\r\n";

    private static string Ev(params string[] lines) => "BEGIN:VEVENT\r\n" + string.Join("\r\n", lines) + "\r\nEND:VEVENT\r\n";

    [Fact]
    public void Reads_a_timed_event_an_all_day_event_and_escaped_text()
    {
        var r = IcsImport.Parse(Cal(
            Ev("UID:a1", "DTSTART:20261120T093000", "SUMMARY:Stand-up\\, team A"),
            Ev("UID:a2", "DTSTART;VALUE=DATE:20261125", "DTEND;VALUE=DATE:20261126", "SUMMARY:Holiday")), Now, "work.ics");
        Assert.Equal(2, r.Events.Count);
        var standup = r.Events.Single(e => e.Uid == "a1");
        Assert.Equal(new DateTime(2026, 11, 20), standup.Date);
        Assert.Equal(new TimeSpan(9, 30, 0), standup.Time);
        Assert.Equal("Stand-up, team A", standup.Title);
        Assert.Equal("work.ics", standup.Source);
        var holiday = r.Events.Single(e => e.Uid == "a2");
        Assert.Null(holiday.Time);
        Assert.Equal(new DateTime(2026, 11, 25), holiday.Date);
    }

    [Fact]
    public void Utc_and_zoned_times_land_in_local_time()
    {
        var r = IcsImport.Parse(Cal(
            Ev("UID:u", "DTSTART:20261120T150000Z", "SUMMARY:Utc"),
            Ev("UID:z", "DTSTART;TZID=America/New_York:20261120T100000", "SUMMARY:Zoned")), Now, "x.ics");
        var expectedUtc = DateTime.SpecifyKind(new DateTime(2026, 11, 20, 15, 0, 0), DateTimeKind.Utc).ToLocalTime();
        var utc = r.Events.Single(e => e.Uid == "u");
        Assert.Equal(expectedUtc.Date + expectedUtc.TimeOfDay, utc.Start);
        // 10:00 in New York in November (EST, UTC−5) is 15:00 UTC — the same moment.
        Assert.Equal(utc.Start, r.Events.Single(e => e.Uid == "z").Start);
    }

    [Fact]
    public void Folded_lines_alarms_and_cancelled_events_are_handled()
    {
        var r = IcsImport.Parse(Cal(
            "BEGIN:VEVENT\r\nUID:f\r\nDTSTART:20261121T080000\r\nSUMMARY:A very long\r\n  title\r\nBEGIN:VALARM\r\nSUMMARY:Alarm text\r\nTRIGGER:-PT10M\r\nEND:VALARM\r\nEND:VEVENT\r\n",
            Ev("UID:c", "DTSTART:20261122T080000", "STATUS:CANCELLED", "SUMMARY:Called off")), Now, "x.ics");
        Assert.Equal("A very long title", Assert.Single(r.Events).Title);
        Assert.Equal(1, r.Skipped);
    }

    [Fact]
    public void Weekly_events_repeat_on_their_days_within_the_window()
    {
        // Mondays and Wednesdays since 2025, ten weeks past the window start: only dates from 30 days ago on are kept.
        var r = IcsImport.Parse(Cal(Ev("UID:w", "DTSTART:20250106T090000", "RRULE:FREQ=WEEKLY;BYDAY=MO,WE", "SUMMARY:Gym")), Now, "x.ics");
        Assert.All(r.Events, e => Assert.True(e.Date.DayOfWeek is DayOfWeek.Monday or DayOfWeek.Wednesday));
        Assert.All(r.Events, e => Assert.InRange(e.Date, Now.Date.AddDays(-30), Now.Date.AddDays(366)));
        Assert.Contains(r.Events, e => e.Date == new DateTime(2026, 11, 18));   // a Wednesday
        Assert.InRange(r.Events.Count, 100, 115);                               // two a week for ~13 months
    }

    [Fact]
    public void Count_until_interval_and_excluded_dates_are_respected()
    {
        var r = IcsImport.Parse(Cal(
            Ev("UID:n", "DTSTART:20261116T100000", "RRULE:FREQ=DAILY;COUNT=5", "EXDATE:20261118T100000", "SUMMARY:Sprint"),
            Ev("UID:u", "DTSTART:20261101T100000", "RRULE:FREQ=WEEKLY;INTERVAL=2;UNTIL=20261231T235959Z", "SUMMARY:Review"),
            Ev("UID:m", "DTSTART;VALUE=DATE:20260131", "RRULE:FREQ=MONTHLY;COUNT=4", "SUMMARY:Rent")), Now, "x.ics");
        Assert.Equal(new[] { 16, 17, 19, 20 }, r.Events.Where(e => e.Uid == "n").Select(e => e.Date.Day).ToArray());
        Assert.Equal(new[] { 1, 15, 29, 13, 27 }, r.Events.Where(e => e.Uid == "u").Select(e => e.Date.Day).ToArray());
        // The 31st repeats only in months that have one; COUNT counts real dates (Jan, Mar, May, Jul) — all before the window.
        Assert.DoesNotContain(r.Events, e => e.Uid == "m");
    }

    [Fact]
    public void A_moved_occurrence_replaces_the_series_date()
    {
        var r = IcsImport.Parse(Cal(
            Ev("UID:s", "DTSTART:20261116T090000", "RRULE:FREQ=DAILY;COUNT=5", "SUMMARY:Daily"),
            Ev("UID:s", "RECURRENCE-ID:20261118T090000", "DTSTART:20261118T140000", "SUMMARY:Daily (moved)")), Now, "x.ics");
        var wed = r.Events.Where(e => e.Date == new DateTime(2026, 11, 18)).ToList();
        Assert.Equal("Daily (moved)", Assert.Single(wed).Title);
        Assert.Equal(new TimeSpan(14, 0, 0), wed[0].Time);
        Assert.Equal(5, r.Events.Count);
    }

    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    /// <summary>The days a rule gives, as "MM-dd", for an event at 9:00.</summary>
    private static string Days(string first, string rule, string? until = null) => string.Join(" ",
        IcsImport.Parse(Cal(Ev("UID:d", $"DTSTART:{first}T090000", "RRULE:" + rule)), Now, "x.ics", Berlin).Events
            .Where(e => until is null || string.CompareOrdinal(e.Date.ToString("yyyyMMdd"), until) <= 0).Select(e => e.Date.ToString("MM-dd")));

    [Theory]
    [InlineData("20261119", "FREQ=DAILY;BYDAY=MO,TU,WE,TH,FR;COUNT=4", "11-19 11-20 11-23 11-24")]         // no weekends
    [InlineData("20261119", "FREQ=DAILY;INTERVAL=10;COUNT=3", "11-19 11-29 12-09")]
    [InlineData("20261103", "FREQ=WEEKLY;INTERVAL=2;BYDAY=TU,SU;COUNT=4;WKST=MO", "11-03 11-08 11-17 11-22")]
    [InlineData("20261103", "FREQ=WEEKLY;INTERVAL=2;BYDAY=TU,SU;COUNT=4;WKST=SU", "11-03 11-15 11-17 11-29")]
    [InlineData("20261115", "FREQ=MONTHLY;BYMONTHDAY=15,-1;COUNT=4", "11-15 11-30 12-15 12-31")]
    [InlineData("20261110", "FREQ=MONTHLY;BYDAY=2TU;COUNT=3", "11-10 12-08 01-12")]
    [InlineData("20261127", "FREQ=MONTHLY;BYDAY=-1FR;COUNT=3", "11-27 12-25 01-29")]
    [InlineData("20261102", "FREQ=MONTHLY;BYDAY=1MO,3MO;COUNT=4", "11-02 11-16 12-07 12-21")]
    [InlineData("20261130", "FREQ=MONTHLY;BYDAY=MO,TU,WE,TH,FR;BYSETPOS=-1;COUNT=3", "11-30 12-31 01-29")]     // the last weekday
    [InlineData("20261110", "FREQ=MONTHLY;BYDAY=TU;BYSETPOS=2;COUNT=2", "11-10 12-08")]                        // how Outlook writes 2TU
    [InlineData("20101225", "FREQ=YEARLY", "12-25")]
    [InlineData("20101225", "FREQ=YEARLY;BYMONTH=12;BYMONTHDAY=25", "12-25")]
    [InlineData("20101125", "FREQ=YEARLY;BYMONTH=11;BYDAY=4TH", "11-26")]                                      // Thanksgiving
    [InlineData("20200229", "FREQ=YEARLY", "")]                                                                // no 29 February in 2027
    [InlineData("20261119", "FREQ=DAILY;UNTIL=20261121", "11-19 11-20 11-21")]
    [InlineData("20261119", "FREQ=DAILY;UNTIL=20261121T075959Z", "11-19 11-20")]                               // a second before 9:00 in Berlin
    [InlineData("20261119", "FREQ=DAILY;INTERVAL=2147483647", "11-19")]
    public void Rules_give_the_days_other_calendars_show(string first, string rule, string days) => Assert.Equal(days, Days(first, rule));

    [Fact]
    public void An_old_endless_series_keeps_its_rhythm()
    {
        Assert.StartsWith("10-20 10-23", Days("20000101", "FREQ=DAILY;INTERVAL=3"));   // 9,789 days after 1 January 2000
        Assert.Equal("10-29 11-12 11-26", Days("20201119", "FREQ=WEEKLY;INTERVAL=2", "20261130"));
    }

    [Theory]
    [InlineData("FREQ=YEARLY;BYWEEKNO=47")]
    [InlineData("FREQ=YEARLY;BYYEARDAY=100")]
    [InlineData("FREQ=YEARLY;BYMONTHDAY=20")]
    [InlineData("FREQ=HOURLY")]
    [InlineData("FREQ=WEEKLY;BYDAY=2TU")]
    [InlineData("FREQ=WEEKLY;BYDAY=XX")]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=99")]
    [InlineData("FREQ=DAILY;UNTIL=someday")]
    public void Unsupported_rules_keep_the_first_date_only_and_are_counted(string rule)
    {
        var r = IcsImport.Parse(Cal(Ev("UID:a", "DTSTART:20261120T090000", "RRULE:" + rule), Ev("UID:b", "DTSTART:20200120T090000", "RRULE:" + rule)), Now, "x.ics", Berlin);
        Assert.Equal(("a", new DateTime(2026, 11, 20)), (Assert.Single(r.Events).Uid, r.Events[0].Date));
        Assert.Equal((1, 1), (r.FirstDateOnly, r.OutOfReach));
        var text = IcsImport.Report(r, 1, 0, "x.ics").Text;
        Assert.Contains("only its first date", text);
        Assert.Contains("isn't between 30 days ago", text);
    }

    [Fact]
    public void A_series_that_ended_long_ago_is_no_news_whatever_its_rule()
    {
        var r = IcsImport.Parse(Cal(Ev("UID:a", "DTSTART:20200120T090000", "RRULE:FREQ=YEARLY;BYYEARDAY=20;UNTIL=20220101T000000Z")), Now, "x.ics", Berlin);
        Assert.Equal((0, 0, 0), (r.Events.Count, r.FirstDateOnly, r.OutOfReach));
    }

    [Fact]
    public void A_series_is_repeated_in_its_own_zone_and_then_converted()
    {
        // Sundays 23:00 in New York are Mondays in Berlin: 5:00, but 4:00 in the two weeks when only America has changed its clocks.
        var r = IcsImport.Parse(Cal(Ev("UID:s", "DTSTART;TZID=America/New_York:20261115T230000", "RRULE:FREQ=WEEKLY;BYDAY=SU")), Now, "x.ics", Berlin);
        Assert.All(r.Events, e => Assert.Equal(DayOfWeek.Monday, e.Date.DayOfWeek));
        TimeSpan? At(int y, int m, int d) => r.Events.Single(e => e.Date == new DateTime(y, m, d)).Time;
        Assert.Equal([TimeSpan.FromHours(5), TimeSpan.FromHours(4), TimeSpan.FromHours(4), TimeSpan.FromHours(5)],
            new[] { At(2027, 3, 8), At(2027, 3, 15), At(2027, 3, 22), At(2027, 3, 29) }.Select(t => t!.Value));
    }

    [Fact]
    public void Until_exdate_and_moved_dates_match_across_zones()
    {
        // 04:00 UTC on a Monday is the Sunday 23:00 the series means. The last date is exactly UNTIL.
        var r = IcsImport.Parse(Cal(
            Ev("UID:s", "DTSTART;TZID=America/New_York:20261115T230000", "RRULE:FREQ=WEEKLY;UNTIL=20261214T040000Z", "EXDATE:20261123T040000Z", "SUMMARY:Call"),
            Ev("UID:s", "RECURRENCE-ID:20261130T040000Z", "DTSTART:20261201T100000Z", "SUMMARY:Moved"),
            Ev("UID:s", "RECURRENCE-ID;VALUE=DATE:20261206", "DTSTART:20261207T040000Z", "STATUS:CANCELLED")), Now, "x.ics", Berlin);
        Assert.Equal(["11-16 05:00 Call", "12-01 11:00 Moved", "12-14 05:00 Call"], r.Events.Select(e => $"{e.Start:MM-dd HH:mm} {e.Title}"));
    }

    [Fact]
    public void A_time_the_clock_change_skips_or_repeats_follows_the_standard()
    {
        // 2:30 doesn't exist in New York on 14 March 2027: it means 3:30. 1:30 on 1 November 2026 comes twice: it means the first.
        var r = IcsImport.Parse(Cal(
            Ev("UID:b", "DTSTART;TZID=America/New_York:20261101T013000"),
            Ev("UID:a", "DTSTART;TZID=America/New_York:20270314T023000")), Now, "x.ics", TimeZoneInfo.Utc);
        Assert.Equal([new DateTime(2026, 11, 1, 5, 30, 0), new DateTime(2027, 3, 14, 7, 30, 0)], r.Events.Select(e => e.Start!.Value));
    }

    private static List<CalendarEvent> Import(List<CalendarEvent> all, params string[] events)
    {
        var r = IcsImport.Parse(Cal(events), Now, "x.ics", Berlin);
        IcsImport.Merge(all, r.Events, r.Replaces);
        return all;
    }

    [Theory]
    [InlineData("STATUS:CANCELLED", "")]                            // called off
    [InlineData("RRULE:FREQ=DAILY;UNTIL=20261001T000000Z", "")]     // ended before the window
    [InlineData("RRULE:FREQ=DAILY;COUNT=1", "EXDATE:20260901T090000")]
    public void A_series_with_nothing_left_takes_its_old_copies_along(string change, string more)
    {
        var all = Import([new() { Date = Now.Date, Title = "Typed by hand" }],
            Ev("UID:s", "DTSTART:20260901T090000", "RRULE:FREQ=DAILY"), Ev("UID:other", "DTSTART:20261120T090000"));
        Assert.True(all.Count > 300);
        Import(all, Ev("UID:s", "DTSTART:20260901T090000", change, more));
        Assert.Equal([null, "other"], all.Select(e => e.Uid));
    }

    [Fact]
    public void One_cancelled_date_on_its_own_takes_only_that_date_along()
    {
        var all = Import([], Ev("UID:s", "DTSTART:20261119T090000", "RRULE:FREQ=DAILY;COUNT=3"));
        Import(all, Ev("UID:s", "RECURRENCE-ID:20261120T080000Z", "DTSTART:20261120T090000", "STATUS:CANCELLED"));
        Assert.Equal([19, 21], all.Select(e => e.Date.Day));
    }

    [Fact]
    public void One_moved_date_on_its_own_leaves_the_rest_of_the_series()
    {
        var all = Import([], Ev("UID:s", "DTSTART:20261119T090000", "RRULE:FREQ=DAILY;COUNT=3"));
        all[2].TravelMinutes = 20;
        var moved = Ev("UID:s", "RECURRENCE-ID:20261120T080000Z", "DTSTART:20261125T150000", "SUMMARY:Moved");
        Import(all, moved);
        Assert.Equal([19, 21, 25], all.Select(e => e.Date.Day));
        Assert.Equal(20, all.Single(e => e.Date.Day == 21).TravelMinutes);
        Import(all, moved);   // the same mail opened twice
        Assert.Equal([19, 21, 25], all.Select(e => e.Date.Day));
        // The whole series again, with the change in it: everything is replaced, nothing doubled.
        Import(all, Ev("UID:s", "DTSTART:20261119T090000", "RRULE:FREQ=DAILY;COUNT=3"), moved);
        Assert.Equal([19, 21, 25], all.Select(e => e.Date.Day).Order());
    }

    [Fact]
    public void Old_copies_stay_when_the_file_says_nothing_new_about_them()
    {
        // Older than the window (history, not a change) and unreadable (we don't know).
        List<CalendarEvent> all = [new() { Uid = "old", Date = new(2026, 9, 1) }, new() { Uid = "bad", Date = Now.Date }];
        Import(all, Ev("UID:old", "DTSTART;VALUE=DATE:20260901"), Ev("UID:bad", "DTSTART:soon"));
        Assert.Equal(2, all.Count);
        Import(all, Ev("UID:bad", "DTSTART;VALUE=DATE:20290101"));   // moved beyond the window
        Assert.Equal("old", Assert.Single(all).Uid);
    }

    [Fact]
    public void A_crowded_file_is_read_to_the_end_and_keeps_the_nearest_dates()
    {
        var file = Enumerable.Range(0, 8).Select(i => Ev($"UID:s{i}", "DTSTART:20260101T090000", "RRULE:FREQ=DAILY"))
            .Append(Ev("UID:s0", "RECURRENCE-ID:20261119T090000", "DTSTART:20261119T150000", "SUMMARY:Moved"))
            .Append(Ev("UID:last", "DTSTART:20261120T090000")).ToArray();
        var r = IcsImport.Parse(Cal(file), Now, "x.ics", Berlin);
        Assert.True(r.Truncated);
        Assert.Equal(2000, r.Events.Count);
        Assert.Equal(Now.Date, r.Events[0].Date);                       // what is still to come goes before what has been
        Assert.Contains(r.Events, e => e.Uid == "last");
        Assert.Equal(8, r.Events.Count(e => e.Date == new DateTime(2026, 11, 19)));
        Assert.Equal(new TimeSpan(15, 0, 0), r.Events.Single(e => e.Uid == "s0" && e.Date == new DateTime(2026, 11, 19)).Time);
        Assert.Contains("2,000", IcsImport.Report(r, 2000, 0, "x.ics").Text);
    }

    [Fact]
    public void Hostile_files_end_quickly()
    {
        var daily = string.Concat(Enumerable.Repeat(Ev("DTSTART;VALUE=DATE:20200101", "DTEND;VALUE=DATE:20210101", "RRULE:FREQ=DAILY"), 50_000));
        var counted = string.Concat(Enumerable.Repeat(Ev("DTSTART:16010101T000000", "RRULE:FREQ=YEARLY;BYDAY=MO;COUNT=2147483647"), 50_000));
        var zones = string.Concat(Enumerable.Range(0, 50_000).Select(i => Ev("UID:z", $"RECURRENCE-ID;TZID=No/Where{i}:20261119T000000", $"DTSTART;TZID=No/Where{i}:20261119T000000")));
        var edges = Ev("DTSTART:00010101T000000Z", "RRULE:FREQ=WEEKLY") + Ev("DTSTART:99991231T235959Z", "EXDATE:99991231T235959Z", "RRULE:FREQ=MONTHLY;UNTIL=99991231T235959Z");
        foreach (var events in new[] { daily, counted, zones, edges })
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Assert.InRange(IcsImport.Parse(Cal(events), Now, "x.ics", Berlin).Events.Count, 0, 2000);
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), $"{events[..80]}: {clock.Elapsed}");
        }
    }

    [Fact]
    public void The_message_says_what_happened()
    {
        Assert.Equal(("Events imported", "2 events from x.ics are in the island's calendar now. 1 cancelled or unreadable event was left out."),
            IcsImport.Report(new([new(), new()], 1), 2, 0, "x.ics"));
        Assert.Equal("No events found", IcsImport.Report(new([], 0), 0, 0, "x.ics").Title);
        Assert.Contains("3 old copies", IcsImport.Report(new([], 1), 0, 3, "x.ics").Text);
    }

    [Fact]
    public void Reimporting_replaces_instead_of_doubling()
    {
        var all = new List<CalendarEvent> { new() { Date = Now.Date, Title = "Typed by hand" } };
        var first = IcsImport.Parse(Cal(Ev("UID:r", "DTSTART:20261120T090000", "SUMMARY:Old title")), Now, "x.ics").Events;
        Assert.Equal(1, IcsImport.Merge(all, first));
        var again = IcsImport.Parse(Cal(Ev("UID:r", "DTSTART:20261120T100000", "SUMMARY:New title")), Now, "x.ics").Events;
        IcsImport.Merge(all, again);
        Assert.Equal(2, all.Count);
        Assert.Equal("New title", all.Single(e => e.Uid == "r").Title);
        Assert.Contains(all, e => e.Title == "Typed by hand");
    }

    [Fact]
    public void Garbage_does_not_throw()
    {
        var r = IcsImport.Parse("BEGIN:VEVENT\nDTSTART:notadate\nSUMMARY:x\nEND:VEVENT\nrandom: text\n:\n", Now, "x.ics");
        Assert.Empty(r.Events);
        Assert.Equal(1, r.Skipped);
    }
}
