using System.Globalization;
using WinOrbit.Island;
using WinOrbit.Launcher;
using Xunit;

namespace WinOrbit.Tests;

public class LauncherPlanTests
{
    private static readonly DateTime Now = new(2026, 12, 24, 14, 10, 20);   // a Thursday afternoon

    [Fact]
    public void A_file_of_that_name_is_shown_above_the_plan() => SettingsDesk.Run(() =>
    {
        const string Typed = "birthday party 12 june";
        // As if Windows Search had just answered.
        var answer = typeof(FileSearch).GetField("_last", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
        var type = answer.FieldType;
        answer.SetValue(null, Activator.CreateInstance(type, Typed, new[] { new FileSearch.Found("C:/Pictures/Birthday party 12 June", true, Now) }));
        try
        {
            var keys = LauncherIndex.Search(Typed, []).Select(i => (i.Key, i.Kind)).ToList();
            var file = keys.FindIndex(k => k.Kind == ItemKind.File);
            var plan = keys.FindIndex(k => k.Key == "act:plan");
            Assert.True(file >= 0 && plan > file, string.Join(", ", keys.Select(k => k.Key)));
        }
        finally { FileSearch.Clear(); }
    });

    private static string? Read(string query) => PlanCommand.Parse(query, Now) is not { } p ? null :
        $"{p.Title} | {p.Date:yyyy-MM-dd} {(p.Time is { } t ? $"{t:hh\\:mm}" : "all day")}{(p.Travel > 0 ? $" -{p.Travel}" : "")}{(p.Guess.Length > 0 ? $" ? {p.Guess}" : "")}";

    [Theory]
    [InlineData("dentist fri 3pm", "Dentist | 2026-12-25 15:00")]
    [InlineData("dentist tue 4pm leave 20 min before", "Dentist | 2026-12-29 16:00 -20")]
    [InlineData("call mum tomorrow 18:30", "Call mum | 2026-12-25 18:30")]
    [InlineData("Dentist Friday 3 PM", "Dentist | 2026-12-25 15:00")]
    [InlineData("dentist, fri at 3.30pm", "Dentist | 2026-12-25 15:30")]
    [InlineData("3pm fri dentist", "Dentist | 2026-12-25 15:00")]
    [InlineData("fri 3pm dentist", "Dentist | 2026-12-25 15:00")]
    [InlineData("tomorrow at 9 stand-up", "Stand-up | 2026-12-25 09:00 ? morning")]
    [InlineData("team sync mon 10:00", "Team sync | 2026-12-28 10:00 ? morning")]
    [InlineData("team sync mon 08:30", "Team sync | 2026-12-28 08:30")]                       // written the 24-hour way
    [InlineData("dentist fri 3:30", "Dentist | 2026-12-25 15:30 ? afternoon")]                // nobody has a dentist at 3:30 at night
    [InlineData("dentist fri at 3", "Dentist | 2026-12-25 15:00 ? afternoon")]
    [InlineData("dinner with sam sat at 8", "Dinner with sam | 2026-12-26 20:00 ? evening")]
    [InlineData("dinner tonight at 8", "Dinner | 2026-12-24 20:00")]
    [InlineData("gym tomorrow morning at 7", "Gym | 2026-12-25 07:00")]
    [InlineData("gym tomorrow evening at 7", "Gym | 2026-12-25 19:00")]
    [InlineData("gym at 7", "Gym | 2026-12-24 19:00 ? evening")]                              // seven this morning has passed
    [InlineData("gym at 7pm", "Gym | 2026-12-24 19:00")]
    [InlineData("barber at 15:30", "Barber | 2026-12-24 15:30")]
    [InlineData("lunch 13:00", "Lunch | 2026-12-25 13:00 ? tomorrow")]                        // one o'clock has passed
    [InlineData("physio 2pm", "Physio | 2026-12-25 14:00 ? tomorrow")]
    [InlineData("lunch tomorrow at noon", "Lunch | 2026-12-25 12:00")]
    [InlineData("film day after tomorrow 9pm", "Film | 2026-12-26 21:00")]
    [InlineData("dentist thu 4pm", "Dentist | 2026-12-24 16:00 ? today")]
    [InlineData("dentist thu 2pm", "Dentist | 2026-12-31 14:00")]                             // today's has passed
    [InlineData("dentist next tue 4pm", "Dentist | 2026-12-29 16:00 ? next week")]
    [InlineData("dentist next fri 4pm", "Dentist | 2027-01-01 16:00 ? next week")]
    [InlineData("dentist 3 jan 3pm", "Dentist | 2027-01-03 15:00")]
    [InlineData("dentist jan 3rd at 3pm", "Dentist | 2027-01-03 15:00")]
    [InlineData("dentist sun 3 jan 3pm", "Dentist | 2027-01-03 15:00")]
    [InlineData("dentist 5 may 2027 9:15am", "Dentist | 2027-05-05 09:15")]
    [InlineData("dentist 24 dec 1pm", "Dentist | 2027-12-24 13:00 ? 2027")]                   // over for this year
    [InlineData("dentist weds 3pm", "Dentist | 2026-12-30 15:00")]
    [InlineData("dentist tmr 3pm", "Dentist | 2026-12-25 15:00")]
    [InlineData("dentist tommorow 3pm", "Dentist | 2026-12-25 15:00")]
    [InlineData("holiday drinks 23 dec 2027 5pm", "Holiday drinks | 2027-12-23 17:00")]
    [InlineData("leap day party 29 feb 8pm", "Leap day party | 2028-02-29 20:00 ? 2028")]
    [InlineData("mum's birthday 12 march", "Mum's birthday | 2027-03-12 all day")]
    [InlineData("dentist friday", "Dentist | 2026-12-25 all day")]
    [InlineData("lunch with sam on monday", "Lunch with sam | 2026-12-28 all day")]
    [InlineData("flight to rome sat 6am leave 2h 30m before", "Flight to rome | 2026-12-26 06:00 -150")]
    [InlineData("leave half an hour before dentist fri 4pm", "Dentist | 2026-12-25 16:00 -30")]
    [InlineData("dentist fri 4pm, leave an hour early", "Dentist | 2026-12-25 16:00 -60")]
    [InlineData("office 365 training mon 2pm", "Office 365 training | 2026-12-28 14:00")]
    [InlineData("call of duty with ali fri 8pm", "Call of duty with ali | 2026-12-25 20:00")]
    public void Plans(string query, string understood) => Assert.Equal(understood, Read(query));

    [Theory]
    [InlineData("may 5")] [InlineData("7zip")] [InlineData("office 2024")] [InlineData("windows 11")] [InlineData("photos 3")] [InlineData("call of duty")]
    [InlineData("fri 3pm")] [InlineData("friday")] [InlineData("3pm")] [InlineData("dentist")] [InlineData("")]           // no title, or no day or time
    [InlineData("call of duty friday")] [InlineData("black friday")] [InlineData("friday night lights")] [InlineData("edge of tomorrow")] [InlineData("sat nav")]
    [InlineData("sun")] [InlineData("may")] [InlineData("march madness")] [InlineData("windows 11 dec")] [InlineData("usa today")] [InlineData("monday.com")]
    [InlineData("wedding photos 5 may")] [InlineData("weather tomorrow")] [InlineData("weather fri 3pm")] [InlineData("what's on friday")]
    [InlineData("john 3:16")] [InlineData("monitor 16:10")] [InlineData("ubuntu 22.04")] [InlineData("python 3.12")] [InlineData("matchbox twenty 3am")]
    [InlineData("3am eternal")] [InlineData("look at 7")] [InlineData("high noon")] [InlineData("tokyo 3pm")] [InlineData("1080p")] [InlineData("12*7")]
    [InlineData("shutdown at 11pm")] [InlineData("night light at 9pm")] [InlineData("turn off wifi at 9pm")] [InlineData("restart at 3am")] [InlineData("look at 7pm")]
    [InlineData("bbc one 9pm")] [InlineData("san jose 3pm")] [InlineData("3 doors down 9pm")] [InlineData("pizza delivery 9pm")] [InlineData("snapshot at 10:30")] [InlineData("notes 5pm")]
    [InlineData("train times london fri 5pm")] [InlineData("sat exam")] [InlineData("email from friday 3pm")] [InlineData("good friday")] [InlineData("friday the 13th")] [InlineData("f1 sunday")]
    [InlineData("doctor who 25 dec")] [InlineData("psalm 23:4")] [InlineData("news at 10")] [InlineData("screenshot 2026-12-24 14:10")] [InlineData("office march 2025")] [InlineData("sunday times")]
    [InlineData("time in tokyo")] [InlineData("timer 5 min")] [InlineData("remind me friday 3pm dentist")] [InlineData("10 km to mi")]
    public void Ordinary_searches_stay_searches(string query) => Assert.Null(Read(query));

    [Theory]
    [InlineData("dentist today 9am")]               // over
    [InlineData("dentist 3 jan 2020 3pm")]          // no such year is read, and 3 jan 2020 is long gone
    [InlineData("dentist 31 feb 3pm")]
    [InlineData("dentist sat 3 jan 3pm")]           // the 3rd is a Sunday
    [InlineData("dentist fri 25:00")]
    [InlineData("dentist fri 3")]                   // three o'clock, or the 3rd?
    [InlineData("gym every fri 6pm")]               // repeating events can't be typed
    [InlineData("meeting fri 2-3pm")]
    [InlineData("meeting fri 2pm to 3pm")]
    [InlineData("dentist mon or tue 3pm")]
    [InlineData("dentist on the 13th 3pm")]
    [InlineData("dentist 3/1 3pm")]
    [InlineData("dentist last friday 3pm")]
    [InlineData("dentist in 2 days 3pm")]
    [InlineData("call mum tomorrow 3pm gmt")]
    [InlineData("dentist fri 4pm leave at 3:20")]
    [InlineData("dentist fri leave 20 min before")] // before what?
    [InlineData("dentist fri 4pm leave 20 h before")]
    [InlineData("dentist fri 4pm leave 99999999999999 h before")]
    [InlineData("dentist fri 4pm leave 20")] [InlineData("dentist fri 4pm leaving 20 min before")] [InlineData("dentist fri 4pm leave 1h30 before")]
    [InlineData("dentist fri leave 3pm")]           // that is the leaving time, not the dentist's
    [InlineData("dentist friday at half 3")] [InlineData("dentist fri at 3ish")] [InlineData("dentist at 3.30 fri")]
    [InlineData("dentist fridays 3pm")] [InlineData("gym weekdays 6pm")] [InlineData("gym daily at 6pm")]
    [InlineData("dentist this week 3pm")] [InlineData("dentist in a week 3pm")]
    [InlineData("call mum after 5pm")] [InlineData("call mum before 5pm fri")]
    [InlineData("party fri night 1am")]             // Saturday's one o'clock
    [InlineData("gym tomorrow morning 5pm")] [InlineData("dentist tomorrow afternoon at 11")]
    [InlineData("barber at \u0661\u0665:\u0663\u0660")] [InlineData("dentist \u0665 may 3pm")]   // Arabic digits, which int.Parse can't take
    public void Unclear_words_make_no_plan(string query) => Assert.Null(Read(query));

    [Fact]
    public void Tonight_at_one_is_not_this_afternoon()
    {
        var morning = new DateTime(2026, 12, 24, 10, 0, 0);
        Assert.Null(PlanCommand.Parse("drinks tonight at 1", morning));
        Assert.Equal(new TimeSpan(20, 0, 0), PlanCommand.Parse("drinks tonight at 8", morning)?.Time);
    }

    [Fact]
    public void The_result_says_everything_that_was_understood()
    {
        var was = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            string Said(string q, bool h24 = true) => PlanCommand.Said(PlanCommand.Parse(q, Now)!, Now, h24, TimeZoneInfo.Utc);
            Assert.Equal("Fri 1 Jan, 15:00", Said("dentist 1 jan 3pm"));
            Assert.Equal("Fri 1 Jan, 15:00, leave 14:40", Said("dentist 1 jan 3pm leave 20 min before"));
            Assert.Equal("Fri 1 Jan, 3 PM, leave 2:40 PM", Said("dentist 1 jan 3pm leave 20 min before", false));
            Assert.Equal("Sat 26 Dec, 00:20, leave 23:40 on Fri 25 Dec", Said("train sat 00:20 leave 40 min before"));
            Assert.Equal("Fri 12 Mar, all day", Said("mum's birthday 12 march"));
            Assert.Equal("Fri 3 Dec 2027, all day", Said("mum's birthday 3 december"));
        }
        finally { CultureInfo.CurrentCulture = was; }
    }

    [Fact]
    public void Reminder_lines_are_left_to_reminders()
    {
        foreach (var q in new[] { "remind me at 15:30 to call the bank", "remind me tomorrow at 9 stand-up", "remind me to pay rent tomorrow at 10am" })
        {
            Assert.NotNull(ReminderCommand.Parse(q, Now));
            Assert.Null(PlanCommand.Parse(q, Now));
        }
    }

    [Theory]
    [InlineData("9:30 Stand-up", "2026-12-29 09:30", "Stand-up", 0)]                // the picked day, a Tuesday
    [InlineData("14:30 Dentist", "2026-12-29 14:30", "Dentist", 0)]
    [InlineData("9.15 Gym", "2026-12-29 09:15", "Gym", 0)]
    [InlineData("Dentist 14:30", "2026-12-29 14:30", "Dentist", 0)]
    [InlineData("Gym fri 6pm", "2026-12-25 18:00", "Gym", 0)] [InlineData("Gym fri 6 PM", "2026-12-25 18:00", "Gym", 0)]
    [InlineData("4pm Dentist leave 20 min before", "2026-12-29 16:00", "Dentist", 20)]
    [InlineData("Bins out", "2026-12-29", "Bins out", 0)]
    [InlineData("3 books to return", "2026-12-29", "3 books to return", 0)]
    [InlineData("\u0663:\u0663\u0660 Barber", "2026-12-29", "\u0663:\u0663\u0660 Barber", 0)]
    [InlineData("Swim 6pm", "2026-12-29 18:00", "Swim", 0)]                         // typing here already means adding
    [InlineData("Black friday sale", "2026-12-29", "Black friday sale", 0)]
    public void The_calendar_line_reads_the_same_words(string text, string when, string title, int travel)
    {
        var (ev, _) = IslandWindow.QuickAdd(text, new DateTime(2026, 12, 29), Now);
        Assert.Equal(DateTime.Parse(when, CultureInfo.InvariantCulture), ev.Start ?? ev.Date);
        Assert.Equal(when.Length > 10, ev.Time is not null);
        Assert.Equal((title, travel), (ev.Title, ev.TravelMinutes));
    }

    [Fact]
    public void The_calendar_takes_a_past_day_you_picked() =>
        Assert.Equal(new DateTime(2026, 12, 1, 9, 0, 0), IslandWindow.QuickAdd("9am Dentist", new DateTime(2026, 12, 1), Now).Event.Start);
}
