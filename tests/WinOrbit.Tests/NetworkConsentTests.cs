using WinOrbit.Core;
using Xunit;

namespace WinOrbit.Tests;

public class NetworkConsentTests
{
    private static PrivacySettings Paused() => new()
    {
        WeatherEnabled = true, WeatherPlace = "Portland", LyricsEnabled = true, UpdateCheck = true
    };

    [Fact]
    public void Updates_alone_do_not_authorize_song_or_location_requests()
    {
        var p = Paused();
        p.SetAutomaticUpdates(true);
        Assert.True(p.NetworkAllowed && p.UpdateAsked && p.UpdateCheck);
        Assert.False(p.WeatherEnabled);
        Assert.False(p.LyricsEnabled);
        Assert.Equal("Portland", p.WeatherPlace);
    }

    [Fact]
    public void Welcome_lyrics_do_not_resume_weather_or_updates()
    {
        var p = Paused();
        p.SetWelcomeLyrics(true);
        Assert.True(p.NetworkAllowed && p.LyricsEnabled);
        Assert.False(p.WeatherEnabled);
        Assert.False(p.UpdateCheck);
        p.SetAutomaticUpdates(true);
        Assert.True(p.LyricsEnabled && p.UpdateCheck);
    }

    [Fact]
    public void Declining_and_explicit_master_resume_preserve_unrelated_choices()
    {
        var p = Paused();
        p.SetAutomaticUpdates(false);
        Assert.True(p.UpdateAsked && !p.UpdateCheck);
        Assert.False(p.NetworkAllowed);
        p.NetworkAllowed = true;
        p.SetAutomaticUpdates(true);
        p.SetWelcomeLyrics(true);
        Assert.True(p.WeatherEnabled && p.UpdateCheck && p.LyricsEnabled);
    }
}
