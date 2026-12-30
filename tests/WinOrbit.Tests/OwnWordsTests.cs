using System.Text.Json;
using WinOrbit.Core;
using WinOrbit.Launcher;
using Xunit;

namespace WinOrbit.Tests;

public class OwnWordsTests
{
    private static (StepKind, string) Read(string line) =>
        OwnWords.Read(line, a => a is "Spotify" or "paint.net" or "Focus", a => a is "timer 50 min" or "Focus");

    [Theory]
    [InlineData("https://example.com/a?b={}", nameof(StepKind.Link), "https://example.com/a?b={}")]
    [InlineData("  youtube.com/feed ", nameof(StepKind.Link), "https://youtube.com/feed")]
    [InlineData("spotify:playlist:37i9", nameof(StepKind.Link), "spotify:playlist:37i9")]
    [InlineData("\"C:\\Work\\Plan.docx\"", nameof(StepKind.File), "C:\\Work\\Plan.docx")]
    [InlineData("Spotify", nameof(StepKind.App), "Spotify")]
    [InlineData("paint.net", nameof(StepKind.App), "paint.net")]
    [InlineData("timer 50 min", nameof(StepKind.Action), "timer 50 min")]
    [InlineData("open sesame", nameof(StepKind.Unknown), "open sesame")]
    [InlineData("file:///C:/Windows/System32/calc.exe", nameof(StepKind.Unknown), "file:///C:/Windows/System32/calc.exe")]
    [InlineData("ms-msdt:/id", nameof(StepKind.Unknown), "ms-msdt:/id")]
    [InlineData("javascript:alert(1)", nameof(StepKind.Unknown), "javascript:alert(1)")]
    [InlineData("https://bank.com@evil.com/", nameof(StepKind.Unknown), "https://bank.com@evil.com/")]
    [InlineData("calc.exe /x", nameof(StepKind.Unknown), "calc.exe /x")]
    [InlineData("", nameof(StepKind.Unknown), "")]
    public void A_line_is_read(string line, string kind, string value) => Assert.Equal((Enum.Parse<StepKind>(kind), value), Read(line));

    [Theory]
    [InlineData("https://e.com/s?q={}", "lofi beats & rain", "https://e.com/s?q=lofi%20beats%20%26%20rain")]
    [InlineData("https://e.com/s?q={}", "", "https://e.com/")]
    [InlineData("https://e.com/s", "", "https://e.com/s")]
    [InlineData("https://{}/", "a/../b", null)]
    [InlineData("{}", "file:///C:/x.exe", null)]
    public void What_is_typed_stays_inside_the_address(string step, string typed, string? address) => Assert.Equal(address, OwnWords.Link(step, typed));

    private static readonly List<DayKind> Kinds = [new() { Id = "work", Name = "Work" }, new() { Id = "study", Name = "Study" }];

    [Theory]
    [InlineData("pause")]                              // nothing plays now, but it is still a step
    [InlineData("play")]
    [InlineData("next song")]
    [InlineData("volume 20")]
    [InlineData("mute discord")]                       // installed, but not in the mixer now
    [InlineData("stop the music after this song")]
    [InlineData("sleep timer off")]
    [InlineData("stop")]
    [InlineData("stop work")]
    [InlineData("start study")]
    public void A_phrase_is_understood_whatever_the_pc_is_doing(string step) => Assert.True(OwnWords.Understood(step, Kinds, true, () => ["Discord"]));

    /// <summary>The list has these only during a rest, so a word holding one must be understood outside it too.</summary>
    [Theory]
    [InlineData("End quiet")]
    [InlineData("Bring the island back")]
    public void The_way_out_of_a_rest_is_always_a_step(string step) => Assert.Equal(StepKind.Action, OwnWords.Read(step, []).Kind);

    [Fact]
    public void Only_phrases_that_mean_something_are_understood()
    {
        foreach (var step in new[] { "open sesame", "mute nobody", "Spotify", "stop everything" }) Assert.False(OwnWords.Understood(step, Kinds, true, () => ["Discord"]));
        Assert.False(OwnWords.Understood("stop work", null, true, () => []));      // the day isn't in use
    }

    [Theory]
    [InlineData("pause", null, false, false, true)]
    [InlineData("play the music", null, true, false, true)]
    [InlineData("play", null, false, false, false)]    // there was nothing to play
    [InlineData("next song", null, false, false, false)]
    [InlineData("volume 20", null, false, false, false)]
    [InlineData("stop the music after this song", null, false, false, false)]
    [InlineData("sleep timer off", null, false, false, true)]
    [InlineData("sleep timer off", null, false, true, false)]
    [InlineData("stop", null, false, false, true)]
    [InlineData("stop work", null, false, false, true)]
    [InlineData("stop work", "study", false, false, true)]
    [InlineData("start work", "work", false, false, true)]
    [InlineData("stop work", "work", false, false, false)]
    [InlineData("start work", "study", false, false, false)]
    public void A_step_with_nothing_to_do_worked_only_if_it_is_so_already(string step, string? tracked, bool playing, bool sleeping, bool so) =>
        Assert.Equal(so, OwnWords.AlreadySo(step, WinOrbit.Day.DayWords.Read(step, Kinds, true), tracked, playing, sleeping));

    [Fact]
    public void The_longest_word_wins_and_only_some_take_more()
    {
        LauncherWord yt = new() { Name = "yt", Steps = ["https://e.com/?q={}"] }, music = new() { Name = "yt music", Steps = ["https://m.com/?q={}"] }, study = new() { Name = "Study", Steps = ["timer 50 min"] };
        LauncherWord[] all = [yt, music, study, new() { Name = "" }];
        Assert.Equal((yt, "lofi beats"), OwnWords.Find("yt lofi beats", all));
        Assert.Equal((music, "jazz"), OwnWords.Find("YT Music jazz", all));
        Assert.Equal((yt, ""), OwnWords.Find("yt ", all));
        Assert.Equal((study, ""), OwnWords.Find("study", all));
        Assert.Null(OwnWords.Find("study desk", all));      // a search, not the word
        Assert.Null(OwnWords.Find("ytx", all));
        Assert.Null(OwnWords.Find("", all));
    }

    [Fact]
    public void Names_are_checked()
    {
        LauncherWord[] others = [new() { Name = "Study" }];
        Assert.Null(OwnWords.Wrong("work", others));
        foreach (var bad in new[] { "", "study", "/files", new string('a', 33), "clip", "file", "Files", "file tax" }) Assert.NotNull(OwnWords.Wrong(bad, others));
        Assert.NotNull(WinOrbit.Services.WindowPlaces.Wrong("Undo"));   // "desk undo" puts the windows back
        Assert.Null(WinOrbit.Services.WindowPlaces.Wrong("Work"));
    }

    [Fact]
    public void A_word_says_what_it_opens() =>
        Assert.Equal("Plan · Work · youtube.com · timer 50 min", OwnWords.Says(new() { Steps = [@"C:\Work\Plan.docx", @"D:\Work\", "https://www.youtube.com/?q={}", "timer 50 min"] }));

    [Fact]
    public void A_backup_brings_no_files_from_other_computers()
    {
        List<LauncherWord> restored = [new() { Name = "a", Steps = [@"\\far\share\x.exe", @"\\nas\films", @"C:\x.txt", "Spotify"] }];
        Assert.Equal(1, OwnWords.DropRemote(restored, [new() { Name = "mine", Steps = [@"\\nas\films"] }]));
        Assert.Equal([@"\\nas\films", @"C:\x.txt", "Spotify"], restored[0].Steps);
        Assert.Equal(0, OwnWords.DropRemote(null, []));
    }

    [Fact]
    public void Old_settings_have_no_words()
    {
        Assert.Empty(JsonSerializer.Deserialize<AppSettings>("{\"General\":{}}", Json.ReadOptions)!.General.LauncherWords);
        var kept = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(new AppSettings { General = { LauncherWords = [new() { Name = "yt", Steps = ["a"] }] } }), Json.ReadOptions)!;
        Assert.Equal("yt", Assert.Single(kept.General.LauncherWords).Name);
    }
}
