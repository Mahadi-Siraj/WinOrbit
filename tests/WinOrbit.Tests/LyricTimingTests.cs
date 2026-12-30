using System.IO;
using WinOrbit.Core;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class LyricTimingTests
{
    private static List<LyricLine> Lrc(string text) => LyricFile.Parse(text)!;
    private static IReadOnlyList<SungLine> Build(string text, double duration = 0) => LyricTiming.Build(Lrc(text), duration);

    // ---------------------------------------------------------------- reading the file

    [Fact]
    public void Word_times_in_the_file_are_kept()
    {
        var line = Assert.Single(Lrc("[00:18.89] <00:18.89>We're <00:19.25>no <00:19.53>strangers <00:20.07>to <00:20.33>love <00:21.00>"));
        Assert.Equal("We're no strangers to love", line.Text);
        Assert.Equal(new[] { "We're", "no", "strangers", "to", "love", "" }, line.Words!.Select(w => w.Text));
        Assert.Equal(19.53, line.Words![2].At.TotalSeconds, 3);
    }

    [Fact]
    public void Syllables_are_joined_into_words()
    {
        var line = Assert.Single(Lrc("[00:01.00]<00:01.00>hel<00:01.30>lo <00:01.60>my <00:01.90>friend"));
        Assert.Equal(new[] { "hello", "my", "friend" }, line.Words!.Select(w => w.Text));
        Assert.Equal(1.6, line.Words![1].At.TotalSeconds, 3);
    }

    [Fact]
    public void Several_words_behind_one_time_share_it_out()
    {
        var w = Assert.Single(Lrc("[00:01.00]<00:01.00>one two <00:02.00>three"))!.Words!;
        Assert.Equal(new[] { "one", "two", "three" }, w.Select(x => x.Text));
        Assert.InRange(w[1].At.TotalSeconds, 1.2, 1.8);
    }

    [Fact]
    public void A_repeated_line_moves_its_word_times_along()
    {
        var lines = Lrc("[00:10.00][01:00.00]<00:10.00>stay <00:10.50>here");
        Assert.Equal(60.5, lines[1].Words![1].At.TotalSeconds, 3);
    }

    [Theory]
    [InlineData("[00:10.00]<00:55.00>way <00:02.00>off")]          // out of order
    [InlineData("[00:10.00]<03:10.00>much <03:11.00>too late")]
    [InlineData("[00:10.00]<xx:yy>broken words")]
    public void Nonsense_word_times_are_ignored_and_the_line_is_kept(string lrc)
    {
        var line = Assert.Single(Lrc(lrc));
        Assert.Null(line.Words);
        Assert.Equal(10, line.At.TotalSeconds);
    }

    [Fact]
    public void A_file_offset_moves_every_line()
    {
        var lines = Lrc("[offset:+500]\n[00:10.00]a\n[00:00.20]b");
        Assert.Equal(new[] { 0, 9.5 }, lines.Select(l => l.At.TotalSeconds));
    }

    // ---------------------------------------------------------------- when each word is sung

    [Fact]
    public void Real_word_times_are_used_exactly()
    {
        var line = Assert.Single(Build("[00:18.89]<00:18.89>We're <00:19.25>no <00:19.53>strangers <00:20.07>to <00:20.33>love <00:21.00>\n"));
        Assert.True(line.Exact);
        Assert.Equal(new[] { 18.89, 19.25, 19.53, 20.07, 20.33 }, line.Words.Select(w => Math.Round(w.At, 2)));
        Assert.Equal(21, line.Words[^1].End, 2);
    }

    [Fact]
    public void Line_times_give_estimated_words_in_order_inside_the_line()
    {
        var lines = Build("[00:10.00]I left the window open for the rain\n[00:14.00]and every light came in instead");
        var words = lines[0].Words;
        Assert.False(lines[0].Exact);
        Assert.Equal(8, words.Count);
        Assert.Equal(10, words[0].At, 3);
        for (var i = 1; i < words.Count; i++) { Assert.True(words[i].At > words[i - 1].At); Assert.Equal(words[i].At, words[i - 1].End, 6); }
        Assert.True(words[^1].End <= 14);
        Assert.True(words[3].End - words[3].At > words[2].End - words[2].At);   // "window" takes longer than "the"
    }

    [Fact]
    public void A_long_pause_after_a_line_stays_a_pause()
    {
        var lines = Build("[00:10.00]we were never only passing through\n[00:40.00]and then the band came back\n[00:43.00]to play it one more time\n[00:46.00]before the lights went out");
        Assert.True(lines[0].Words[^1].End < 16, $"stretched to {lines[0].Words[^1].End}");
        Assert.Equal(40, lines[0].End, 3);   // but the picture stays until the next line
    }

    [Fact]
    public void An_empty_line_ends_the_singing()
    {
        var lines = Build("[00:10.00]one two three four five six seven eight\n[00:12.00]\n[00:30.00]next");
        Assert.Equal(2, lines.Count);
        Assert.True(lines[0].Words[^1].End <= 12);
        Assert.Equal(30, lines[0].End, 3);
    }

    [Fact]
    public void Fast_words_are_shown_two_or_three_together()
    {
        var words = Build("[00:10.00]I said a hip hop the hippie the hippie to the hip hip hop\n[00:11.50]and you do not stop")[0].Words;
        Assert.InRange(words.Count, 4, 9);
        Assert.All(words, w => Assert.InRange(w.Text.Split(' ').Length, 1, 3));
        Assert.Equal("I said a hip hop the hippie the hippie to the hip hip hop", string.Join(" ", words.Select(w => w.Text)));
    }

    [Fact]
    public void One_word_and_last_lines_work()
    {
        var lines = Build("[00:10.00]Stay\n[00:20.00]Goodbye", duration: 200);
        Assert.Equal("Stay", Assert.Single(lines[0].Words).Text);
        Assert.InRange(lines[0].Words[0].End, 10.2, 13);
        Assert.InRange(lines[1].End, 21, 200);
    }

    [Fact]
    public void Words_without_spaces_are_cut_into_short_pieces()
    {
        var words = Build("[00:10.00]君の名前を呼んでいた\n[00:15.00]hello")[0].Words;
        Assert.True(words.Count >= 3);
        Assert.All(words, w => Assert.InRange(w.Text.Length, 1, 5));
        Assert.Equal("君の名前を呼んでいた", string.Concat(words.Select(w => w.Text)));
    }

    [Theory]
    [InlineData("[00:10.00]نحن لم نكن فقط عابرين\n[00:14.00]x")]
    [InlineData("[00:10.00]мы никогда не были просто прохожими\n[00:14.00]x")]
    [InlineData("[00:10.00]हम कभी सिर्फ गुज़र नहीं रहे थे\n[00:14.00]x")]
    public void Other_alphabets_get_a_moment_for_every_word(string lrc)
    {
        var words = Build(lrc)[0].Words;
        Assert.InRange(words.Count, 4, 8);
        Assert.All(words, w => Assert.True(w.End > w.At));
    }

    [Fact]
    public void Music_notes_alone_are_not_words()
    {
        var lines = Build("[00:01.00]♪\n[00:05.00]hello there\n[00:09.00]♪ ♪");
        Assert.Equal("hello there", string.Join(" ", Assert.Single(lines).Words.Select(w => w.Text)));
    }

    [Fact]
    public void Two_lines_at_the_same_moment_become_one_with_the_second_underneath()
    {
        var line = Build("[00:10.00]hola mundo\n[00:10.00]hello world\n[00:14.00]x")[0];
        Assert.Equal("hola mundo", string.Join(" ", line.Words.Select(w => w.Text)));
        Assert.Equal("hello world", line.Also);
    }

    [Fact]
    public void Every_word_keeps_its_order_and_length_for_any_file()
    {
        var random = new Random(7);
        for (var round = 0; round < 300; round++)
        {
            var at = 0.0;
            var lines = Enumerable.Range(0, 12).Select(_ => new LyricLine(TimeSpan.FromSeconds(at += random.NextDouble() * random.Next(1, 20)),
                string.Join(' ', Enumerable.Range(0, random.Next(0, 26)).Select(_ => new string('a', random.Next(1, 15)))))).ToList();
            var built = LyricTiming.Build(lines, at + random.Next(-20, 20));
            var last = double.NegativeInfinity;
            foreach (var l in built)
            {
                Assert.True(l.End > l.At || l.Words.Count == 0);
                foreach (var w in l.Words)
                {
                    Assert.True(double.IsFinite(w.At) && w.At >= last - 1e-9 && w.End > w.At, $"round {round}");
                    last = w.At;
                }
            }
        }
    }

    // ---------------------------------------------------------------- finding the moment, maps, nudges

    [Fact]
    public void The_line_at_a_moment()
    {
        var lines = Build("[00:10.00]one two\n[00:14.00]three four");
        Assert.Equal(-1, LyricTiming.LineAt(lines, 9.9));
        Assert.Equal(0, LyricTiming.LineAt(lines, 10));
        Assert.Equal(1, LyricTiming.LineAt(lines, 500));
    }

    [Fact]
    public void A_jump_to_a_line_that_lands_a_hair_early_still_counts_as_that_line()
    {
        var lines = Build("[01:36.00]one two\n[01:40.10]three four\n[01:44.00]five six");
        // What a paused player reports after that jump with the words set 0.1 s later: cut to whole ticks.
        var position = TimeSpan.FromSeconds(lines[1].At + 0.1).TotalSeconds;
        Assert.Equal(1, Island.MusicMode.LineNow(lines, position, 0.1));
        Assert.Equal(1, Island.MusicMode.LineNow(lines, Math.Floor(position * 1000) / 1000 - 0.001, 0.1));
        Assert.Equal(0, Island.MusicMode.LineNow(lines, position - 1, 0.1));
    }

    [Fact]
    public void Long_lines_become_several_star_maps_of_nine_words_at_most()
    {
        var text = string.Join(' ', Enumerable.Range(1, 25).Select(i => i == 12 ? "word12," : $"word{i}"));
        var lines = LyricTiming.Build(new[] { new LyricLine(TimeSpan.FromSeconds(10), text), new LyricLine(TimeSpan.FromSeconds(30), "x") }, 60);
        var maps = LyricTiming.Maps(lines);
        Assert.Equal(4, maps.Count);
        Assert.All(maps, m => Assert.InRange(m.Words.Count, 1, LyricTiming.MostStars));
        Assert.Equal(text, string.Join(' ', maps.Take(3).SelectMany(m => m.Words).Select(w => w.Text)));
        for (var i = 1; i < maps.Count; i++) Assert.Equal(maps[i].At, maps[i - 1].End, 6);
    }

    [Fact]
    public void A_nudge_is_kept_per_song_without_its_name_and_stays_within_five_seconds()
    {
        var music = new MusicModeSettings();
        var key = MusicModeSettings.SongKey("Golden Hour", "Someone");
        Assert.DoesNotContain("golden", key, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(key, MusicModeSettings.SongKey(" golden hour ", "SOMEONE"));
        Assert.Equal(0, music.NudgeFor(key));
        music.SetNudge(key, 0.3); Assert.Equal(0.3, music.NudgeFor(key));
        music.SetNudge(key, 99); Assert.Equal(5, music.NudgeFor(key));
        music.SetNudge(key, 0); Assert.Empty(music.Nudges);
        for (var i = 0; i < 700; i++) music.SetNudge("song" + i, 1);
        Assert.InRange(music.Nudges.Count, 1, 500);
        Assert.Equal(1, music.NudgeFor("song699"));
    }
}

public class OddLyricsFileTests
{
    [Fact]
    public void A_time_on_every_character_still_gives_words()
    {
        var line = Assert.Single(LyricTiming.Build(LyricFile.Parse("[00:10.00]<00:10.00>君<00:10.40>の<00:10.80>名<00:11.20>前<00:11.60>を<00:12.00>呼<00:12.40>ぶ")!, 60));
        Assert.True(line.Exact);
        Assert.Equal(new[] { "君の", "名前を", "呼ぶ" }, line.Words.Select(w => w.Text));
        Assert.Equal(new[] { 10, 10.8, 12 }, line.Words.Select(w => Math.Round(w.At, 2)));
        Assert.Equal("君の名前を呼ぶ", line.Text);
    }

    [Theory]
    [InlineData("日々を、人々の声")]
    [InlineData("君の、名前。「時々」思う")]
    [InlineData("夜空のstarを見る")]
    [InlineData("你好，世界！")]
    [InlineData("ありがとう…君")]
    [InlineData("愛してる?君")]
    public void Text_without_spaces_gains_none_and_keeps_its_repeat_marks(string text)
    {
        var words = LyricTiming.Split(text);
        Assert.Equal(text.Replace("star", " star "), LyricTiming.Join(words));
        Assert.DoesNotContain(words, w => w[0] == '々');
    }

    [Theory]
    [InlineData("[00:20.00]We're [00:20.50]no [00:21.00]strangers")]
    [InlineData("[00:20.00] [00:20.00]We're [00:20.50]no [00:21.00]strangers")]
    [InlineData("[00:20.00]<00:20.00>We're <00:20.50>no <00:21.00>strangers")]
    public void Word_times_in_square_brackets_are_times_not_words(string lrc)
    {
        var line = Assert.Single(LyricFile.Parse(lrc)!);
        Assert.Equal("We're no strangers", line.Text);
        Assert.Equal(new[] { 20, 20.5, 21 }, line.Words!.Select(w => w.At.TotalSeconds));
    }

    [Theory]
    [InlineData("[00:20.00]Hold [00:23.00]on", 23)]
    [InlineData("[00:20.00]Hold on[00:26.00]", 23)]
    public void Two_words_with_times_keep_them(string lrc, double second)
    {
        var line = Assert.Single(LyricFile.Parse(lrc)!);
        Assert.Equal("Hold on", line.Text);
        Assert.Equal(new[] { 20, second }, line.Words!.Take(2).Select(w => w.At.TotalSeconds));
    }

    [Theory]
    [InlineData("[00:10.00][01:00.00]We're [00:10.50]no [00:11.00]strangers", 10.5)]
    [InlineData("[00:10.00][01:00.00]We're no strangers[00:11.50]", 10.5)]
    public void A_repeat_stays_a_repeat_when_the_words_have_times_too(string lrc, double second)
    {
        var lines = LyricFile.Parse(lrc)!;
        Assert.Equal(new[] { 10.0, 60 }, lines.Select(l => l.At.TotalSeconds));
        Assert.Equal(new[] { second, second + 50 }, lines.Select(l => l.Words![1].At.TotalSeconds));
    }

    [Fact]
    public void One_endless_line_is_read_quickly()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        LyricFile.Parse("[00:01.00]" + new string('x', 500_000) + "\n" + string.Concat(Enumerable.Repeat("[00:01.00]", 50_000)));
        Assert.True(clock.ElapsedMilliseconds < 5000, clock.ElapsedMilliseconds + " ms");
    }

    [Fact]
    public void A_single_word_with_its_own_time_is_not_shown_twice()
    {
        var lines = LyricFile.Parse("[00:20.00] [00:20.10]We're [00:20.50]no\n[00:30.00] [00:30.40]Stay")!;
        Assert.Equal(new[] { "We're no", "Stay" }, lines.Select(l => l.Text));
        Assert.Equal(2, LyricFile.Parse("[00:30.00][00:31.50]Hey")!.Count);   // an ordinary file: sung twice
    }

    [Fact]
    public void A_space_between_two_line_times_keeps_the_repeat()
    {
        var lines = LyricFile.Parse("[00:10.00] [01:00.00]again and again")!;
        Assert.Equal(new[] { 10.0, 60 }, lines.Select(l => l.At.TotalSeconds));
        Assert.All(lines, l => Assert.Equal("again and again", l.Text));
    }
}

public class OwnLyricsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("winorbit-lyrics").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    private string Write(string text) { var p = Path.Combine(_dir, "in.txt"); File.WriteAllText(p, text); return p; }

    [Fact]
    public async Task An_added_file_is_used_with_the_internet_off_until_it_is_removed()
    {
        var own = new OwnLyrics(Path.Combine(_dir, "lyrics"));
        var privacy = new PrivacySettings();
        var service = new LyricsService(new NetworkGate(() => privacy), () => privacy) { Own = own };
        var song = LyricsService.Recording.From("Golden Hour", "Someone", "", TimeSpan.FromMinutes(3));
        Assert.Null(await service.Follow(song));

        Assert.Null(own.Add("Golden Hour", "Someone", Write("[00:01.00]my own words")));
        Assert.Equal("my own words", Assert.Single((await service.Follow(song))!).Text);
        Assert.Same(service.Follow(song), service.Follow(song));   // the views reload when the task changes
        Assert.Null(await service.Follow(song with { Title = "Another" }));
        Assert.DoesNotContain(Directory.GetFiles(Path.Combine(_dir, "lyrics")), f => f.Contains("Golden", StringComparison.OrdinalIgnoreCase));

        Assert.True(own.Remove("Golden Hour", "Someone"));
        Assert.Null(await service.Follow(song));
    }

    [Theory]
    [InlineData("just some words")]
    [InlineData("")]
    [InlineData("[00:01.00]\n[00:02.00]")]
    public void A_file_without_timed_words_is_refused(string text)
    {
        var own = new OwnLyrics(Path.Combine(_dir, "lyrics"));
        Assert.NotNull(own.Add("a", "b", Write(text)));
        Assert.Null(own.For("a", "b"));
    }

    [Fact]
    public void Older_text_formats_are_read_or_refused_but_never_garbled()
    {
        var old = System.Text.CodePagesEncodingProvider.Instance.GetEncoding(1252)!;
        const string cafe = "[00:01.00]un café à Paris";
        foreach (var bytes in new[] { old.GetBytes(cafe), System.Text.Encoding.UTF8.GetBytes(cafe), [.. System.Text.Encoding.Unicode.GetPreamble(), .. System.Text.Encoding.Unicode.GetBytes(cafe)] })
            Assert.Equal(cafe, OwnLyrics.Decode(bytes, old));
        var chinese = System.Text.CodePagesEncodingProvider.Instance.GetEncoding(936)!;
        Assert.Null(OwnLyrics.Decode(chinese.GetBytes("[00:01.00]你好世界"), old));
        var korean = System.Text.CodePagesEncodingProvider.Instance.GetEncoding(949)!;
        Assert.Null(OwnLyrics.Decode(korean.GetBytes("[00:12.00]사랑해 baby I can't let you go tonight, no I can't"), old));
        const string polish = "[00:01.00]żółte liście na wietrze, a ja śpiewam tę pieśń";
        var central = System.Text.CodePagesEncodingProvider.Instance.GetEncoding(1250)!;
        Assert.Equal(polish, OwnLyrics.Decode(central.GetBytes(polish), central));
        Assert.Equal("[00:01.00]你好世界", OwnLyrics.Decode(chinese.GetBytes("[00:01.00]你好世界"), chinese));
    }

    [Fact]
    public async Task A_song_with_its_own_file_is_never_looked_up_even_while_the_file_is_locked()
    {
        var folder = Path.Combine(_dir, "lyrics");
        var own = new OwnLyrics(folder);
        Assert.Null(own.Add("Golden Hour", "Someone", Write("[00:01.00]my own words")));
        var privacy = new PrivacySettings { NetworkAllowed = true, LyricsEnabled = true };
        var asked = 0;
        var service = new LyricsService(new NetworkGate(() => privacy), () => privacy) { Own = own, Delay = (_, _) => { asked++; return Task.Delay(-1, TestContext()); } };
        var song = LyricsService.Recording.From("Golden Hour", "Someone", "", TimeSpan.FromMinutes(3));
        using (File.Open(Directory.GetFiles(folder)[0], FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.Null(await service.Follow(song));
        Assert.Equal("my own words", Assert.Single((await service.Follow(song))!).Text);   // read as soon as it can be
        Assert.Equal(0, asked);

        static CancellationToken TestContext() => new(true);
    }

    [Fact]
    public void A_huge_or_missing_file_is_refused()
    {
        var own = new OwnLyrics(Path.Combine(_dir, "lyrics"));
        Assert.NotNull(own.Add("a", "b", Write("[00:01.00]" + new string('x', OwnLyrics.MostBytes))));
        Assert.NotNull(own.Add("a", "b", Path.Combine(_dir, "nowhere.lrc")));
    }
}

public class SongClockTests
{
    [Fact]
    public void Small_corrections_are_eased_in_and_never_run_backwards()
    {
        var clock = new SongClock();
        clock.Tick(10, 0);
        var last = 10.0;
        for (var i = 1; i <= 120; i++)
        {
            var real = i / 60.0;
            var t = clock.Tick(10 + real - 0.2, real);   // the player says we are 0.2 s ahead
            Assert.True(t >= last);
            last = t;
        }
        Assert.InRange(last, 11.8 - 0.05, 11.8 + 0.05);
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(1.5)]
    [InlineData(2)]
    public void Another_playing_speed_is_kept_up_with(double rate)
    {
        var clock = new SongClock();
        clock.Tick(10, 0, true, rate);
        for (var i = 1; i <= 120; i++) Assert.Equal(10 + i / 60.0 * rate, clock.Tick(10 + i / 60.0 * rate, i / 60.0, true, rate), 6);
    }

    [Fact]
    public void A_jump_in_the_song_is_followed_at_once()
    {
        var clock = new SongClock();
        clock.Tick(10, 0);
        Assert.Equal(95, clock.Tick(95, 0.016));
        Assert.Equal(3, clock.Tick(3, 0.032));
    }

    [Fact]
    public void A_paused_song_stands_still()
    {
        var clock = new SongClock();
        clock.Tick(10, 0);
        Assert.Equal(10, clock.Tick(10, 5, playing: false));
    }
}
