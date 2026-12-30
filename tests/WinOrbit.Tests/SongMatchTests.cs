using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinOrbit.Capture;
using WinOrbit.Core;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

/// <summary>Finding how far a song's words are off by hearing where its singing starts.</summary>
public class SongMatchTests
{
    /// <summary>Lines at uneven moments, as in a song: no shift but the right one fits many of them.</summary>
    private static List<LyricLine> Song(int seed = 1, int count = 45)
    {
        var random = new Random(seed);
        var lines = new List<LyricLine>();
        for (var (at, i) = (12.0, 0); i < count; i++, at += 2.6 + random.NextDouble() * 3.4)
            lines.Add(new LyricLine(TimeSpan.FromSeconds(at), "four words are sung"));
        return lines;
    }

    /// <summary>A voice that sings each line for 1.3 seconds, over a steady band.</summary>
    private static SongSound Sung(List<LyricLine> lines, double later, double from = 0, double to = 200, SongSound? into = null)
    {
        var random = new Random(7);
        var sound = into ?? new SongSound();
        float[] voice = new float[SongSound.Bands], all = new float[SongSound.Bands];
        for (var i = (int)(from * SongSound.Rate); i < to * SongSound.Rate; i++)
        {
            var at = (double)i / SongSound.Rate - later;
            var sings = lines.Any(l => at >= l.At.TotalSeconds && at < l.At.TotalSeconds + 1.3);
            for (var b = 0; b < voice.Length; b++) { voice[b] = (float)((sings ? 1 : 0.05) * (0.6 + random.NextDouble())); all[b] = voice[b] + 0.5f; }
            sound.Put(i, voice, all);
        }
        return sound;
    }

    private static double? Heard(List<LyricLine> words, SongSound sound, double reach = 8, double least = SongMatch.Likely)
    {
        var match = new SongMatch(words, reach, least);
        Assert.Null(match.Look(sound));   // one look is never enough
        return match.Look(sound);
    }

    [Theory]
    [InlineData(4.6)]
    [InlineData(-3.2)]
    [InlineData(1.8)]
    public void Words_that_are_off_are_moved_to_the_singing(double later) =>
        Assert.InRange(Heard(Song(), Sung(Song(), later))!.Value, later - SongMatch.Ahead - 0.2, later - SongMatch.Ahead + 0.3);

    [Fact]
    public void A_longer_beginning_is_found_only_where_that_is_looked_for()
    {
        Assert.InRange(Heard(Song(), Sung(Song(), 14), 20, SongMatch.Certain)!.Value, 13.4, 14.1);
        Assert.Null(Heard(Song(), Sung(Song(), 14)));
    }

    [Fact]
    public void Words_that_already_fit_are_left_alone() => Assert.Equal(0, Heard(Song(), Sung(Song(), 0.2)));

    [Fact]
    public void Another_songs_words_silence_and_a_few_lines_decide_nothing()
    {
        Assert.Null(Heard(Song(2), Sung(Song(), 0), 20, SongMatch.Certain));
        Assert.Null(Heard(Song(), new SongSound()));
        Assert.Null(Heard(Song(count: 4), Sung(Song(count: 4), 3)));
        Assert.Null(Heard([], Sung(Song(), 0)));
        Assert.Null(Heard(Song().Select(l => l with { Text = "♪" }).ToList(), Sung(Song(), 3)));
    }

    [Fact]
    public void A_pause_and_a_jump_only_leave_holes()
    {
        var sound = Sung(Song(), 3, 0, 40);
        Sung(Song(), 3, 95, 170, sound);
        Assert.InRange(Heard(Song(), sound)!.Value, 2.5, 3);
        Assert.True(float.IsNaN(sound.Entries()[70 * SongSound.Rate]));
    }

    [Fact]
    public void Moments_outside_a_song_are_ignored()
    {
        var sound = new SongSound();
        var bands = new float[SongSound.Bands];
        sound.Put(-1, bands, bands);
        sound.Put(int.MaxValue, bands, bands);
        Assert.Equal(0, sound.Count);
        sound.Put(5, bands, bands);
        sound.Put(5, bands, bands);
        Assert.Equal(1, sound.Count);
    }

    [Fact]
    public void Lines_that_all_move_before_the_start_are_not_each_others_translation()
    {
        var lines = LyricFile.Parse("[00:08.00] one\n[00:12.00] two\n[00:12.00] deux\n[00:20.00] three")!;
        Assert.Equal(["two", "deux", "three"], SongMatch.Shifted(lines, -15).Select(l => l.Text));
        Assert.Equal(["two", "deux", "three"], LyricFile.Parse("[offset:15000]\n[00:08.00] one\n[00:12.00] two\n[00:12.00] deux\n[00:20.00] three")!.Select(l => l.Text));
    }

    [Fact]
    public void Moving_the_words_moves_every_word_and_never_before_the_start()
    {
        var lines = LyricFile.Parse("[00:01.00] <00:01.00> one <00:02.00> two\n[00:09.00] three")!;
        var moved = SongMatch.Shifted(lines, -1.5);
        Assert.Equal([0, 7.5], moved.Select(l => l.At.TotalSeconds));
        Assert.Equal(0.5, moved[0].Words![1].At.TotalSeconds, 3);
        Assert.NotEqual(SongMatch.Print(lines), SongMatch.Print(moved));
        Assert.Equal(SongMatch.Print(lines), SongMatch.Print(SongMatch.Shifted(lines, 0)));
    }

    // ------------------------------------------------------------------ the ear

    [Fact]
    public void Sound_belongs_to_the_moment_the_player_was_at()
    {
        var at = DateTimeOffset.UnixEpoch;
        var now = new SongMoment(60, at, 1, 200);
        Assert.Equal(61 * SongSound.Rate, SongEar.Moment(now, at.AddSeconds(1), 200));
        Assert.Equal(58 * SongSound.Rate, SongEar.Moment(now, at.AddSeconds(-2), 200));
        Assert.Equal(62 * SongSound.Rate, SongEar.Moment(now with { Rate = 2 }, at.AddSeconds(1), 200));
        Assert.Null(SongEar.Moment(null, at, 200));
        Assert.Null(SongEar.Moment(now with { Rate = 0 }, at, 200));                 // paused
        Assert.Null(SongEar.Moment(now with { Length = 15 }, at, 200));              // an advert
        Assert.Null(SongEar.Moment(now, at.AddSeconds(150), 200));                   // past the end
        Assert.Null(SongEar.Moment(now, at.AddSeconds(-70), 200));
        Assert.NotNull(SongEar.Moment(now with { Length = 0 }, at, 0));              // a player that gives no length
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    [InlineData(96000)]
    public void The_voice_is_what_both_speakers_play(int rate)
    {
        // 1 kHz in the middle and 2.5 kHz on opposite sides: both are sound, only the first is a voice.
        var format = new AudioMath.Format(rate, 2, 32, true);
        var bytes = new byte[rate * 8];
        for (var i = 0; i < rate; i++)
        {
            float middle = (float)(0.3 * Math.Sin(2 * Math.PI * 1000 * i / rate)), side = (float)(0.3 * Math.Sin(2 * Math.PI * 2500 * i / rate));
            BitConverter.TryWriteBytes(bytes.AsSpan(i * 8), middle + side);
            BitConverter.TryWriteBytes(bytes.AsSpan(i * 8 + 4), middle - side);
        }
        var heard = new List<(DateTimeOffset At, float[] Voice, float[] All)>();
        new VoiceBands(rate, (at, voice, all) => heard.Add((at, [.. voice], [.. all]))).Add(bytes, rate, format, DateTimeOffset.UnixEpoch);
        Assert.InRange(heard.Count, 45, 50);
        Assert.InRange((heard[^1].At - heard[0].At).TotalSeconds / (heard.Count - 1), 0.0199, 0.0201);
        var (_, v, a) = heard[20];
        Assert.Equal(3, Array.IndexOf(v, v.Max()));   // 900 to 1200 Hz
        Assert.True(v[6] < v[3] / 1000);              // 2100 to 2800 Hz
        Assert.True(a[3] > 100 * a[0]);
    }

    // ------------------------------------------------------------------ the words around it

    private sealed class Ear(Action<double> found, Action gaveUp) : IDisposable
    {
        public Action<double> Found => found;
        public Action GaveUp => gaveUp;
        public bool Closed;
        public void Dispose() => Closed = true;
    }

    private sealed class Web(string answer, string search) : System.Net.Http.HttpMessageHandler
    {
        protected override Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request, CancellationToken token)
        {
            var text = request.RequestUri!.AbsolutePath.EndsWith("/search", StringComparison.Ordinal) ? search : answer;
            return Task.FromResult(new System.Net.Http.HttpResponseMessage(text.Length > 0 ? System.Net.HttpStatusCode.OK : System.Net.HttpStatusCode.NotFound) { Content = new System.Net.Http.StringContent(text) });
        }
    }

    private const string Words = "[00:10.00] one\\n[00:20.00] two";
    private readonly MusicModeSettings _music = new();
    private readonly List<Ear> _ears = [];
    private double _reach;

    private LyricsService Service(string answer, string search = "[]")
    {
        var privacy = new PrivacySettings { NetworkAllowed = true, LyricsEnabled = true };
        return new LyricsService(new NetworkGate(() => privacy, new System.Net.Http.HttpClient(new Web(answer, search))), () => privacy)
        {
            Delay = (_, _) => Task.CompletedTask, Clock = () => TimeSpan.FromSeconds(Environment.TickCount64), Settings = () => _music,
            Listen = (_, reach, _, _, found, gaveUp) => { _reach = reach; _ears.Add(new Ear(found, gaveUp)); return _ears[^1]; }
        };
    }

    private static readonly LyricsService.Recording Video = new("Song", "Artist", "", 200);

    [Fact]
    public async Task A_shift_moves_the_words_once_and_is_known_the_next_time()
    {
        var service = Service($"{{\"duration\":200,\"syncedLyrics\":\"{Words}\"}}");
        var renewed = 0;
        service.WordsRenewed += () => renewed++;
        Assert.Equal(10, (await service.Follow(Video))![0].At.TotalSeconds);
        var ear = Assert.Single(_ears);
        ear.Found(2.5);
        Assert.True(ear.Closed);
        Assert.Equal(1, renewed);
        Assert.Equal(12.5, (await service.Follow(Video))![0].At.TotalSeconds);
        ear.Found(9);                                                             // too late to count
        Assert.Equal(12.5, (await service.Follow(Video))![0].At.TotalSeconds);
        service.StopLookup();
        Assert.Equal(12.5, (await service.Follow(Video))![0].At.TotalSeconds);
        Assert.Single(_ears);
        await service.Follow(Video with { Title = "Other" });
        Assert.Equal(2, _ears.Count);                                              // another song is listened to
        service.StopLookup();
        Assert.True(_ears[1].Closed);
    }

    [Fact]
    public async Task Words_of_another_length_wait_for_the_sound()
    {
        var service = Service("", $"[{{\"trackName\":\"Song\",\"artistName\":\"Artist\",\"duration\":180,\"syncedLyrics\":\"{Words}\"}}]");
        Assert.Null(await service.Follow(Video));
        Assert.True(service.Placing);
        Assert.Contains("one", service.Plain);
        Assert.Equal(20, _reach);
        _ears[0].Found(18);
        Assert.False(service.Placing);
        Assert.Equal(28, (await service.Follow(Video))![0].At.TotalSeconds);
    }

    [Fact]
    public async Task Listening_that_gives_up_is_no_longer_announced()
    {
        var service = Service("", $"[{{\"trackName\":\"Song\",\"artistName\":\"Artist\",\"duration\":180,\"syncedLyrics\":\"{Words}\"}}]");
        await service.Follow(Video);
        var renewed = 0;
        service.WordsRenewed += () => renewed++;
        _ears[0].GaveUp();
        Assert.Equal((false, 1), (service.Placing, renewed));
        Assert.Contains("one", service.Plain);
    }

    [Fact]
    public async Task Turning_the_switch_off_stops_listening_at_once()
    {
        var service = Service($"{{\"duration\":200,\"syncedLyrics\":\"{Words}\"}}");
        await service.Follow(Video);
        service.RefreshAccess();
        Assert.False(_ears[0].Closed);
        _music.Listen = false;
        service.RefreshAccess();
        Assert.True(_ears[0].Closed);
        _ears[0].Found(3);
        Assert.Equal(10, (await service.Follow(Video))![0].At.TotalSeconds);
    }

    [Fact]
    public async Task A_song_moved_by_hand_or_the_switch_off_is_left_alone()
    {
        _music.SetNudge(MusicModeSettings.SongKey("Song", "Artist"), 1);
        Assert.NotNull(await Service($"{{\"duration\":200,\"syncedLyrics\":\"{Words}\"}}").Follow(Video));
        _music.Listen = false;
        Assert.NotNull(await Service($"{{\"duration\":200,\"syncedLyrics\":\"{Words}\"}}").Follow(Video with { Title = "Other" }));
        Assert.Empty(_ears);
    }

    [Fact]
    public void Shifts_are_kept_per_song_and_file_within_limits()
    {
        for (var i = 0; i < 1000; i++) _music.SetTiming("s" + i, 1, i);
        Assert.InRange(_music.Timings.Count, 1, 999);
        Assert.Null(_music.TimingFor("s999", 2));
        Assert.Equal(MusicModeSettings.MostTiming, _music.TimingFor("s999", 1));
        _music.SetTiming("s999", 2, double.NaN);
        Assert.Null(_music.TimingFor("s999", 2));
        Assert.Null(_music.TimingFor("s999", 1));
    }

    // ------------------------------------------------------------------ the cover

    [Theory]
    [InlineData(1280, 720, 256, 455, 256)]
    [InlineData(600, 900, 300, 300, 450)]
    [InlineData(120, 90, 256, 120, 90)]
    public void A_cover_keeps_its_shorter_side_sharp_and_is_never_blown_up(int width, int height, int pixels, int w, int h)
    {
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr24, null, new byte[width * height * 3], width * 3)));
        using var file = new System.IO.MemoryStream();
        png.Save(file);
        var cover = MediaService.Cover(file.ToArray(), pixels);
        Assert.InRange(cover.PixelWidth, w - 1, w + 1);
        Assert.InRange(cover.PixelHeight, h - 1, h + 1);
    }

    [Fact]
    public async Task Turning_the_switch_on_listens_to_the_song_that_is_on()
    {
        var service = Service($"{{\"duration\":200,\"syncedLyrics\":\"{Words}\"}}");
        _music.Listen = false;
        await service.Follow(Video);
        Assert.Empty(_ears);
        _music.Listen = true;
        service.RefreshAccess();
        Assert.Single(_ears);
        service.RefreshAccess();
        Assert.Single(_ears);
        _ears[0].Found(2.5);
        Assert.Equal(12.5, (await service.Follow(Video))![0].At.TotalSeconds);
    }
}
