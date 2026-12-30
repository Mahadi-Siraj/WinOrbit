using WinOrbit.Launcher;
using Xunit;
using static WinOrbit.Launcher.LevelCommand;

namespace WinOrbit.Tests;

public class LevelCommandTests
{
    private static readonly string[] Mixer = ["Spotify", "Google Chrome", "Discord", "System sounds"];
    private static Command? Read(string q) => Parse(q, () => Mixer);

    [Theory]
    [InlineData("volume 40", 40)]
    [InlineData("Vol 40%", 40)]
    [InlineData("set the volume to 40 percent", 40)]
    [InlineData("40% volume", 40)]
    [InlineData("volume 0", 0)]
    [InlineData("max volume", 100)]
    [InlineData("volume half", 50)]
    public void The_whole_pc(string q, int to) => Assert.Equal(new Command(What.Volume, to), Read(q));

    [Theory]
    [InlineData("louder", 10)]
    [InlineData("turn it down", -10)]
    [InlineData("turn the volume up", 10)]
    [InlineData("volume down 25", -25)]
    [InlineData("volume up by 5%", 5)]
    [InlineData("turn up the volume", 10)]
    public void Up_and_down(string q, int by) => Assert.Equal(new Command(What.Volume, By: by), Read(q));

    [Theory]
    [InlineData("spotify 30%", "Spotify", 30)]
    [InlineData("spotify volume 30", "Spotify", 30)]
    [InlineData("volume of chrome to 15", "Google Chrome", 15)]
    [InlineData("disc to 5 %", "Discord", 5)]
    public void One_app(string q, string app, int to) => Assert.Equal(new Command(What.Volume, to, App: app), Read(q));

    [Fact]
    public void Mute_brightness_and_songs()
    {
        Assert.Equal(new Command(What.Mute, App: "Discord"), Read("mute discord"));
        Assert.Equal(new Command(What.Unmute, App: "Spotify"), Read("unmute spotify"));
        Assert.Equal(new Command(What.Mute), Read("mute the sound"));
        Assert.False(Read("mute")!.Sure);
        Assert.Null(Parse("mute mic", () => ["Microsoft Teams"]));
        Assert.Null(Parse("unmute my mic", () => ["Microsoft Teams"]));
        Assert.Equal(new Command(What.Mute, App: "Microsoft Teams"), Parse("mute microsoft teams", () => ["Microsoft Teams"]));
        Assert.Equal(new Command(What.Brightness, 50), Read("brightness 50"));
        Assert.Equal(new Command(What.Brightness, By: -10), Read("dimmer"));
        Assert.Equal(new Command(What.Brightness, By: 20), Read("screen brightness up 20"));
        Assert.Equal(What.Next, Read("skip this song")!.What);
        Assert.Equal(What.Pause, Read("pause the music")!.What);
    }

    [Theory]
    [InlineData("")]
    [InlineData("volume")]
    [InlineData("volume 400")]
    [InlineData("brightness 101")]
    [InlineData("volume mixer")]
    [InlineData("mute microphone")]
    [InlineData("mute")]
    [InlineData("spotify 30")]             // a search until it says what the number is
    [InlineData("excel 30%")]              // not in the mixer
    [InlineData("200*15%")]
    [InlineData("15% of 200")]
    [InlineData("next friday 3pm dentist")]
    [InlineData("play store")]
    [InlineData("pause music after this song")]
    [InlineData("sound settings")]
    [InlineData("volume \u0665\u0660")]        // other scripts' digits: a search, never a crash
    [InlineData("brightness \u09EB\u09E6")]
    [InlineData("volume up by \u06F5")]
    [InlineData("spotify \u0663\u0660%")]
    public void Everything_else_stays_a_search(string q) => Assert.True(Read(q) is null or { Sure: false });

    [Fact]
    public void The_mixer_is_only_asked_when_an_app_may_be_named()
    {
        foreach (var q in new[] { "volume 40", "louder", "notepad", "brightness 50", "next", "12*7", "timer 5 min" })
            Parse(q, () => throw new InvalidOperationException(q));
    }

    [Theory]
    [InlineData("music mode", "Now playing", "now playing music mode song lyrics", true)]
    [InlineData("mute mic", "Mute microphone", "microphone mic mute unmute", true)]
    [InlineData("profile study", "Profile: Study", "profile mode Study", true)]
    [InlineData("music maker", "Now playing", "now playing music mode song lyrics", false)]
    public void Words_may_come_from_the_keywords(string query, string title, string keywords, bool found) =>
        Assert.Equal(found, LauncherIndex.Match(query, title, keywords) > 0);

    [Theory]
    [InlineData(40, 0, 90, 40)]
    [InlineData(null, 10, 95, 100)]
    [InlineData(null, -10, 4, 0)]
    public void A_step_never_leaves_the_scale(int? to, int by, int now, int end) => Assert.Equal(end, Target(new Command(What.Volume, to, by), now));
}
