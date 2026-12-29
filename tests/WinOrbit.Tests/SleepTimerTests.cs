using System.Windows.Media;
using WinOrbit.Island;
using WinOrbit.Launcher;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class SleepTimerTests
{
    private sealed class Player : IPlayer
    {
        public bool HasTrack => true;
        public string Title { get; set; } = "First";
        public string Artist => ""; public string Album => ""; public string Source { get; set; } = "Player"; public string DisplayTitle => Title;
        public bool IsPlaying { get; set; } = true;
        public ImageSource? Art => null;
        public TimeSpan Duration { get; set; } = TimeSpan.FromMinutes(3);
        public TimeSpan Position { get; set; }
        public bool CanSeek => true; public bool CanShuffle => false; public bool CanRepeat => false; public bool? Shuffle => null; public MediaRepeat? Repeat => null;
        public event Action? Changed { add { } remove { } }
        public void PlayPause() { } public void Next() { } public void Previous() { }
        public Task<bool> SeekAsync(TimeSpan position) => Task.FromResult(true);
        public Task<bool> ToggleShuffleAsync() => Task.FromResult(true);
        public Task<bool> CycleRepeatAsync() => Task.FromResult(true);
    }

    private sealed class Sound(string id) : ISoundLevel
    {
        public string? Id => id;
        public bool Gone;
        private double _level = 0.5;
        public double? Level { get => Gone ? null : _level; set => _level = value!.Value; }
        public bool Set(double level) { if (!Gone) _level = level; return !Gone; }
    }

    private sealed class Room
    {
        public readonly Player Player = new();
        public readonly Sound Sound = new("headphones"), Speakers = new("speakers");
        public Sound Default;
        public bool OtherPlays;
        public DateTime Now = new(2026, 12, 25, 22, 0, 0, DateTimeKind.Utc);
        public SoundBefore? Before;
        public double? Kept => Before?.Level;
        public int Pauses, Fades;
        public bool? Slept;
        public bool Obeys = true;
        public readonly SleepTimer Timer;
        public Room()
        {
            Default = Sound;
            Timer = Make(null);
            Timer.Fading += () => Fades++;
            Timer.Slept += q => Slept = q;
        }
        public SleepTimer Make(SoundBefore? owed) => new(Player, () => { Pauses++; if (Obeys) Player.IsPlaying = OtherPlays = false; return Task.FromResult(Obeys); }, () => Player.IsPlaying || OtherPlays,
            id => id is null ? Default : new[] { Sound, Speakers }.FirstOrDefault(s => s.Id == id && !s.Gone), v => Before = v, owed, () => Now);
        public void After(double seconds) { Now = Now.AddSeconds(seconds); Timer.Look(); }
    }

    private static void In(Action<Room> test) => WpfTest.Run(() => test(new Room()));

    [Fact]
    public void The_sound_fades_in_the_last_minute_and_is_back_once_everything_is_paused() => In(r =>
    {
        r.Timer.Start(TimeSpan.FromMinutes(30));
        r.After(28 * 60);
        Assert.Equal((0.5, 0, 0.0), (r.Sound.Level!.Value, r.Fades, r.Timer.Down));
        r.After(90);
        Assert.Equal(0.25, r.Sound.Level!.Value, 3);
        Assert.Equal((0.5, 1), (r.Kept!.Value, r.Fades));
        r.After(30);
        Assert.Equal((1, true, 0.5), (r.Pauses, r.Slept, r.Sound.Level!.Value));
        Assert.Null(r.Kept);
        Assert.False(r.Timer.Active);
        Assert.Equal(1, r.Timer.Down);   // dark until someone moves
        r.Timer.Wake();
        Assert.Equal(0, r.Timer.Down);
    });

    [Fact]
    public void Turning_it_up_while_it_fades_means_awake() => In(r =>
    {
        r.Timer.Start(TimeSpan.FromMinutes(10));
        r.After(9 * 60 + 48);
        Assert.Equal(0.1, r.Sound.Level!.Value, 3);
        r.Sound.Level = 0.14;
        r.After(0.2);
        Assert.False(r.Timer.Active);
        Assert.Equal((0.5, 0.0, 0), (r.Sound.Level!.Value, r.Timer.Down, r.Pauses));
        Assert.Null(r.Kept);
    });

    [Fact]
    public void Turning_it_down_while_it_fades_stays_that_way_in_the_morning() => In(r =>
    {
        r.Timer.Start(TimeSpan.FromMinutes(10));
        r.After(9 * 60 + 30);
        Assert.Equal(0.25, r.Sound.Level!.Value, 3);
        r.Sound.Level = 0.1;
        r.After(1);
        Assert.True(r.Timer.Active);
        r.After(60);
        Assert.Equal(0.2, r.Sound.Level!.Value, 3);
    });

    [Fact]
    public void Cancelling_gives_the_sound_back() => In(r =>
    {
        r.Timer.Start(TimeSpan.FromMinutes(10));
        r.After(9 * 60 + 50);
        r.Timer.Cancel();
        Assert.Equal((0.5, 0.0, false), (r.Sound.Level!.Value, r.Timer.Down, r.Timer.Active));
        r.After(60);
        Assert.Equal(0, r.Pauses);
    });

    [Fact]
    public void A_player_that_will_not_pause_stays_silent() => In(r =>
    {
        r.Obeys = false;
        r.Timer.Start(TimeSpan.FromMinutes(10));
        r.After(9 * 60 + 59.9);
        r.After(1);
        Assert.False(r.Slept);
        Assert.True(r.Sound.Level < 0.01);
        Assert.Equal(0.5, r.Kept);         // should the PC go off now, it is loud again tomorrow
        r.After(60);
        Assert.True(r.Sound.Level < 0.01);
        r.Player.IsPlaying = false;        // it stopped by itself later
        r.After(10);
        Assert.Equal(0.5, r.Sound.Level);
        Assert.Null(r.Kept);
    });

    [Fact]
    public void A_player_that_will_not_pause_is_silent_on_the_next_output_too() => In(r =>
    {
        r.Obeys = false;
        r.Timer.Start(TimeSpan.FromMinutes(10));
        r.After(9 * 60 + 59.9);
        r.After(1);
        r.Sound.Gone = true;               // the headphones switch themselves off
        r.Default = r.Speakers;
        r.Timer.OutputsChanged();
        Assert.True(r.Speakers.Level < 0.01);
        r.Timer.WakeIfUsed(TimeSpan.Zero);
        Assert.True(r.Speakers.Level < 0.01);
        r.Player.IsPlaying = false;
        r.After(10);
        Assert.Equal(0.5, r.Speakers.Level);
    });

    [Fact]
    public void The_lights_stay_down_until_someone_uses_the_PC_again() => In(r =>
    {
        r.Timer.Start(TimeSpan.FromMinutes(10));
        r.After(9 * 60 + 59.9);
        r.After(1);
        Assert.Equal((true, 1.0), (r.Slept!.Value, r.Timer.Down));
        r.Now = r.Now.AddHours(8);
        r.Timer.WakeIfUsed(TimeSpan.FromHours(9));      // nobody was there since
        Assert.Equal(1, r.Timer.Down);
        r.Timer.WakeIfUsed(TimeSpan.FromMinutes(5));
        Assert.Equal(0, r.Timer.Down);
    });

    [Fact]
    public void After_a_long_sleep_of_the_PC_it_only_pauses() => In(r =>
    {
        r.Timer.Start(TimeSpan.FromMinutes(10));
        r.After(8 * 3600);
        Assert.Equal((1, 0, 0.5), (r.Pauses, r.Fades, r.Sound.Level!.Value));
    });

    [Fact]
    public void The_end_of_the_song_comes_just_before_the_next_one() => In(r =>
    {
        Assert.True(r.Timer.StartAfterSong());
        r.Player.Position = TimeSpan.FromSeconds(100);
        r.After(0);
        Assert.Equal(0, r.Timer.Down);
        r.Player.Position = TimeSpan.FromSeconds(173.2);   // 6 of the last 12 seconds left before it stops
        r.After(0);
        Assert.Equal(0.25, r.Sound.Level!.Value, 3);
        r.Player.Position = TimeSpan.FromSeconds(60);      // gone back: loud again
        r.After(0);
        Assert.Equal((0.5, 0.0), (r.Sound.Level!.Value, r.Timer.Down));
        r.Player.Position = TimeSpan.FromSeconds(179.3);
        r.After(0);
        Assert.Equal((1, true), (r.Pauses, r.Slept));
    });

    [Fact]
    public void A_song_without_a_length_ends_when_the_next_one_begins() => In(r =>
    {
        r.Player.Duration = TimeSpan.Zero;
        r.Timer.StartAfterSong();
        Assert.Null(r.Timer.Left);
        r.After(600);
        Assert.Equal(0, r.Pauses);
        r.Player.Title = "Second";
        r.After(0);
        Assert.Equal(1, r.Pauses);
    });

    [Fact]
    public void A_paused_song_waits_and_silence_is_no_song() => In(r =>
    {
        r.Timer.StartAfterSong();
        r.Player.Position = TimeSpan.FromSeconds(175);
        r.After(0);
        r.Player.IsPlaying = false;
        r.After(0);
        Assert.True(r.Sound.Level < 0.5);   // may be the moment between two songs
        r.After(6);
        Assert.Equal((0.5, 0, true), (r.Sound.Level!.Value, r.Pauses, r.Timer.Active));
        r.Timer.Cancel();
        Assert.False(r.Timer.StartAfterSong());
    });

    [Fact]
    public void The_next_song_does_not_come_in_loud() => In(r =>
    {
        r.Timer.Start(TimeSpan.FromMinutes(10));
        r.After(9 * 60 + 30);
        r.Player.IsPlaying = false;
        r.After(2);
        Assert.InRange(r.Sound.Level!.Value, 0.2, 0.24);
        r.Player.IsPlaying = true;
        r.After(2);
        Assert.InRange(r.Sound.Level!.Value, 0.19, 0.22);
        Assert.Equal(1, r.Fades);
        r.Player.IsPlaying = false;         // and when the end falls into the gap, everything is paused all the same
        r.After(26);
        Assert.Equal((1, 0.5), (r.Pauses, r.Sound.Level!.Value));
    });

    [Fact]
    public void Another_app_that_plays_behind_a_paused_one_goes_to_sleep_too() => In(r =>
    {
        (r.Player.IsPlaying, r.OtherPlays) = (false, true);
        r.Timer.Start(TimeSpan.FromMinutes(10));
        r.After(9 * 60 + 30);
        Assert.Equal(0.25, r.Sound.Level!.Value, 3);
        r.After(30);
        Assert.Equal((1, false), (r.Pauses, r.OtherPlays));
    });

    [Fact]
    public void Headphones_that_go_out_during_the_fade_get_their_volume_back_later() => In(r =>
    {
        r.Timer.Start(TimeSpan.FromMinutes(10));
        r.After(9 * 60 + 30);
        (r.Sound.Gone, r.Default) = (true, r.Speakers);
        r.Timer.OutputsChanged();
        Assert.Equal(0.25, r.Speakers.Level!.Value, 3);   // the fade goes on where the sound is now
        Assert.Equal((1, "speakers"), (r.Fades, r.Before!.Output));
        r.After(30);
        Assert.Equal(0.5, r.Speakers.Level);
        Assert.Equal(new SoundBefore("headphones", 0.5), r.Before);
        r.Sound.Gone = false;
        r.Timer.OutputsChanged();
        Assert.Equal(0.5, r.Sound.Level);
        Assert.Null(r.Before);
    });

    [Fact]
    public void After_a_power_cut_the_right_output_gets_its_volume_back() => In(r =>
    {
        (r.Sound.Level, r.Sound.Gone, r.Speakers.Level, r.Default) = (0.02, true, 0.3, r.Speakers);
        r.Before = new("headphones", 0.8);
        var next = r.Make(r.Before);
        next.OutputsChanged();
        Assert.Equal(0.3, r.Speakers.Level);
        Assert.NotNull(r.Before);
        r.Sound.Gone = false;
        next.OutputsChanged();
        Assert.Equal(0.8, r.Sound.Level);
        Assert.Null(r.Before);
    });

    [Fact]
    public void Another_app_on_show_does_not_end_the_song() => In(r =>
    {
        r.Timer.StartAfterSong();
        r.Player.Position = TimeSpan.FromSeconds(100);
        r.After(0);
        (r.Player.Title, r.Player.Source) = ("A clip", "Browser");
        r.After(1);
        Assert.Equal((0, true), (r.Pauses, r.Timer.Active));
        Assert.InRange(r.Timer.Left!.Value.TotalSeconds, 78, 79);
        r.After(80);
        Assert.Equal(1, r.Pauses);
    });

    [Fact]
    public void A_player_that_shows_nothing_for_a_moment_has_not_finished() => In(r =>
    {
        r.Player.Duration = TimeSpan.Zero;
        r.Timer.StartAfterSong();
        r.Player.Title = "";
        r.After(1);
        r.After(2);
        Assert.Equal(0, r.Pauses);
        r.After(4);
        Assert.Equal(1, r.Pauses);
    });

    [Fact]
    public void One_live_microphone_means_not_muted()
    {
        Assert.Null(Audio.AllMuted([null]));
        Assert.False(Audio.AllMuted([true, false]));
        Assert.True(Audio.AllMuted([true, null]));
        // The webcam's own microphone was muted before: only the headset is switched, both ways.
        Assert.Equal(["headset"], Audio.ToSwitch([("webcam", true), ("headset", false)], new HashSet<string>(), true));
        Assert.Equal(["headset"], Audio.ToSwitch([("webcam", true), ("headset", true)], new HashSet<string> { "headset" }, false));
        Assert.Equal(["webcam", "headset"], Audio.ToSwitch([("webcam", true), ("headset", true)], new HashSet<string>(), false));
    }

    [Fact]
    public void The_microphone_notes_are_a_short_quiet_sound()
    {
        var wave = MicTone.Wave(true);
        Assert.Equal(wave.Length - 8, BitConverter.ToInt32(wave, 4));
        var samples = Enumerable.Range(0, (wave.Length - 44) / 2).Select(i => Math.Abs((int)BitConverter.ToInt16(wave, 44 + i * 2))).ToList();
        Assert.InRange(samples.Max(), 2000, 8000);
        Assert.True(samples[0] < 200 && samples[^1] < 200);
        Assert.NotEqual(wave, MicTone.Wave(false));
    }

    [Theory]
    [InlineData("sleep timer", 30)]
    [InlineData("Sleep Timer 45", 45)]
    [InlineData("sleep timer 1h 30m", 90)]
    [InlineData("45 min sleep timer", 45)]
    [InlineData("stop the music in 20 min", 20)]
    [InlineData("pause music in an hour", 60)]
    [InlineData("fade out the music in half an hour", 30)]
    public void Phrases_with_a_length(string text, int minutes) => Assert.Equal(new SleepCommand.Command(TimeSpan.FromMinutes(minutes)), SleepCommand.Parse(text));

    [Theory]
    [InlineData("stop the music after this song")]
    [InlineData("sleep after this song")]
    [InlineData("pause at the end of the song")]
    public void Phrases_for_the_end_of_the_song(string text) => Assert.Equal(text.StartsWith("pause", StringComparison.Ordinal) ? null : new SleepCommand.Command(null), SleepCommand.Parse(text));

    [Theory]
    [InlineData("sleep")]
    [InlineData("timer 45")]
    [InlineData("sleep timer tomorrow")]
    [InlineData("sleep timer 0")]
    [InlineData("stop music in 400 hours")]
    [InlineData("music")]
    [InlineData("")]
    public void Other_words_are_left_alone(string text) => Assert.Null(SleepCommand.Parse(text));

    [Fact]
    public void Eyes_get_heavy_and_close_with_the_music()
    {
        Assert.Equal(1, IslandWindow.SleepyLid(false, 1));
        Assert.Equal(0.62, IslandWindow.SleepyLid(true, 0), 3);
        Assert.Equal(0.16, IslandWindow.SleepyLid(true, 1), 3);
    }
}
