using System.Text;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class AiUsageTests
{
    [Theory]
    [InlineData(0, 1200)]
    [InlineData(3800, 1200)]
    [InlineData(4500, 500)]
    [InlineData(9000, 0)]
    public void Busy_sessions_never_hold_the_numbers_back_for_more_than_five_seconds(long waited, long next) => Assert.Equal(next, AiUsage.WaitFor(waited));

    private static (string? Key, UsageEntry Entry)? Parse(string json) => AiUsage.ParseLine(Encoding.UTF8.GetBytes(json));

    private static UsageEntry At(string utc, long tokens, string model = "claude-opus-5-5", string project = "app") =>
        new(DateTime.SpecifyKind(DateTime.Parse(utc, System.Globalization.CultureInfo.InvariantCulture), DateTimeKind.Utc), model, tokens, 0, 0, 0, project);

    [Fact]
    public void A_reply_line_gives_its_tokens_time_model_and_only_the_folder_name()
    {
        var p = Parse("""{"type":"assistant","timestamp":"2026-12-03T10:15:00.000Z","cwd":"C:\\Users\\someone\\Desktop\\WinOrbit","requestId":"req_1","message":{"id":"msg_1","model":"claude-opus-5-5","usage":{"input_tokens":10,"output_tokens":200,"cache_creation_input_tokens":3000,"cache_read_input_tokens":40000}}}""");
        Assert.NotNull(p);
        var (key, e) = p!.Value;
        Assert.Equal("msg_1:req_1", key);
        Assert.Equal(new DateTime(2026, 12, 3, 10, 15, 0, DateTimeKind.Utc), e.At);
        Assert.Equal(DateTimeKind.Utc, e.At.Kind);
        Assert.Equal(43210, e.Total);
        Assert.Equal(3210, e.Fresh);
        Assert.Equal("WinOrbit", e.Project);
    }

    [Theory]
    [InlineData("""{"type":"user","timestamp":"2026-12-03T10:15:00Z","message":{"usage":{"input_tokens":5}}}""")]               // not a reply
    [InlineData("""{"type":"assistant","timestamp":"2026-12-03T10:15:00Z","message":{"model":"<synthetic>","usage":{"input_tokens":5}}}""")]   // placeholder
    [InlineData("""{"type":"assistant","timestamp":"2026-12-03T10:15:00Z","message":{"model":"claude-opus-5-5"}}""")]        // no usage
    [InlineData("""{"type":"assistant","message":{"model":"claude-opus-5-5","usage":{"input_tokens":5}}}""")]                 // no time
    [InlineData("""{"type":"assistant","timestamp":"2026-12-03T10:15:00Z","message":{"model":"claude-opus-5-5","usage":{"input_tokens":0}}}""")]   // used nothing
    [InlineData("""{"type":"assistant", broken""")]
    [InlineData("[1,2,3]")]
    public void Lines_that_are_not_real_replies_are_skipped(string json) => Assert.Null(Parse(json));

    [Fact]
    public void The_same_reply_written_twice_has_the_same_key()
    {
        const string line = """{"type":"assistant","timestamp":"2026-12-03T10:15:00Z","requestId":"r","message":{"id":"m","model":"claude-sonnet-5-5","usage":{"output_tokens":7}}}""";
        Assert.Equal(Parse(line)!.Value.Key, Parse(line)!.Value.Key);
        Assert.Null(Parse("""{"type":"assistant","timestamp":"2026-12-03T10:15:00Z","message":{"model":"claude-sonnet-5-5","usage":{"output_tokens":7}}}""")!.Value.Key);
    }

    [Fact]
    public void A_window_starts_on_the_hour_of_its_first_reply_and_lasts_five_hours()
    {
        var blocks = AiUsage.Blocks(new[] { At("2026-12-03T09:40:00", 100), At("2026-12-03T13:59:00", 50), At("2026-12-03T14:05:00", 7) }, new DateTime(2026, 12, 3, 14, 30, 0, DateTimeKind.Utc));
        Assert.Equal(2, blocks.Count);
        Assert.Equal(new DateTime(2026, 12, 3, 9, 0, 0, DateTimeKind.Utc), blocks[0].Start);
        Assert.Equal(new DateTime(2026, 12, 3, 14, 0, 0, DateTimeKind.Utc), blocks[0].End);
        Assert.Equal(150, blocks[0].Tokens);
        Assert.Equal(2, blocks[0].Replies);
        Assert.False(blocks[0].Active);
        Assert.Equal(new DateTime(2026, 12, 3, 14, 0, 0, DateTimeKind.Utc), blocks[1].Start);   // 14:05 is past 9:00 + 5 h
        Assert.True(blocks[1].Active);
    }

    [Fact]
    public void Nothing_is_running_once_the_last_window_has_ended()
    {
        var blocks = AiUsage.Blocks(new[] { At("2026-12-03T08:10:00", 100) }, new DateTime(2026, 12, 3, 13, 0, 1, DateTimeKind.Utc));
        Assert.False(Assert.Single(blocks).Active);
        Assert.Empty(AiUsage.Blocks(Array.Empty<UsageEntry>(), DateTime.UtcNow));
    }

    [Fact]
    public void The_summary_counts_today_the_last_seven_days_models_and_the_busiest_window()
    {
        var now = new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc);
        var entries = new[]
        {
            At("2026-11-20T10:00:00", 9_000),                                 // outside the seven days, but a past window
            At("2026-11-28T10:00:00", 500),                                   // 5 days ago
            At("2026-12-03T10:30:00", 300, "claude-opus-5-5", "WinOrbit"),
            At("2026-12-03T11:00:00", 100, "claude-haiku-5-5", "WinOrbit"),
            At("2026-12-03T11:30:00", 50, "claude-opus-5-5", "site"),
        };
        var s = AiUsage.Summarize(entries, now, TimeZoneInfo.Utc);
        Assert.Equal(450, s.Today);
        Assert.Equal(3, s.TodayReplies);
        Assert.Equal(new long[] { 0, 500, 0, 0, 0, 0, 450 }, s.Days);
        Assert.Equal(("Opus", 350L), s.Models[0]);
        Assert.Equal(("Haiku", 100L), s.Models[1]);
        Assert.Equal(("WinOrbit", 400L), s.Projects[0]);
        Assert.Equal(9_000, s.Busiest);
        Assert.Equal(450, s.Current!.Tokens);
        Assert.True(s.Any);
    }

    [Fact]
    public void Days_follow_the_local_clock_not_utc()
    {
        // 23:30 UTC on the 2nd is already the 3rd in UTC+3.
        var zone = TimeZoneInfo.CreateCustomTimeZone("plus3", TimeSpan.FromHours(3), "plus3", "plus3");
        var s = AiUsage.Summarize(new[] { At("2026-12-02T23:30:00", 80) }, new DateTime(2026, 12, 3, 6, 0, 0, DateTimeKind.Utc), zone);
        Assert.Equal(80, s.Today);
        Assert.Equal(80, s.Days[6]);
    }

    [Fact]
    public void An_empty_month_says_so()
    {
        var s = AiUsage.Summarize(Array.Empty<UsageEntry>(), DateTime.UtcNow, TimeZoneInfo.Utc);
        Assert.False(s.Any);
        Assert.Null(s.Current);
        Assert.Equal(0, s.Busiest);
    }

    [Theory]
    [InlineData(0, "0")]
    [InlineData(999, "999")]
    [InlineData(12_345, "12.3K")]
    [InlineData(4_560_000, "4.56M")]
    [InlineData(123_400_000, "123M")]
    [InlineData(1_200_000_000, "1.2B")]
    public void Token_counts_read_short(long n, string expected) => Assert.Equal(expected, AiUsage.Tokens(n));

    [Theory]
    [InlineData(30, "under a minute")]
    [InlineData(38 * 60, "38 min")]
    [InlineData(2 * 3600 + 13 * 60 + 20, "2 h 14 min")]
    [InlineData(3 * 3600, "3 h")]
    [InlineData(59 * 60 + 30, "1 h")]
    public void Time_left_reads_like_a_person_would_say_it(int seconds, string expected) => Assert.Equal(expected, AiUsage.Left(TimeSpan.FromSeconds(seconds)));

    [Theory]
    [InlineData(@"C:\Users\someone\Desktop\WinOrbit", "WinOrbit")]
    [InlineData("/home/someone/site/", "site")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Only_a_project_folders_own_name_is_kept(string? path, string expected) => Assert.Equal(expected, AiUsage.Folder(path));

    [Theory]
    [InlineData("claude-opus-5-5", "Opus")]
    [InlineData("claude-3-5-haiku-20241022", "Haiku")]
    [InlineData("claude-fable-5-2", "Fable")]
    [InlineData("some-other-model", "some-other-model")]
    public void Models_group_by_family(string model, string expected) => Assert.Equal(expected, AiUsage.Family(model));

    [Theory]
    [InlineData("Mon", "Mo")]
    [InlineData("火", "火")]
    [InlineData("", "")]
    public void A_day_name_of_one_letter_is_left_whole(string name, string shown) => Assert.Equal(shown, WinOrbit.Island.IslandWindow.DayLetters(name));
}
