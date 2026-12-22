using WinOrbit.Core;
using Xunit;

namespace WinOrbit.Tests;

public class NetworkConsentTests
{
    private static AppSettings Paused(string aiProvider = "local") => new()
    {
        Privacy = { WeatherEnabled = true, WeatherPlace = "Portland", LyricsEnabled = true, UpdateCheck = true },
        Ai = { Enabled = true, Provider = aiProvider }
    };

    [Fact]
    public void Updates_alone_do_not_authorize_song_or_location_requests()
    {
        var s = Paused();
        s.AcceptUpdates(true);
        Assert.True(s.Privacy.NetworkAllowed && s.Privacy.UpdateAsked && s.Privacy.UpdateCheck);
        Assert.False(s.Privacy.WeatherEnabled);
        Assert.False(s.Privacy.LyricsEnabled);
        Assert.Equal("Portland", s.Privacy.WeatherPlace);
    }

    [Fact]
    public void Welcome_lyrics_do_not_resume_weather_or_updates()
    {
        var s = Paused();
        s.AcceptLyrics(true);
        Assert.True(s.Privacy.NetworkAllowed && s.Privacy.LyricsEnabled);
        Assert.False(s.Privacy.WeatherEnabled);
        Assert.False(s.Privacy.UpdateCheck);
        s.AcceptUpdates(true);
        Assert.True(s.Privacy.LyricsEnabled && s.Privacy.UpdateCheck);
    }

    [Theory]
    [InlineData("anthropic", "", false)]
    [InlineData("custom", "https://example.invalid/v1", false)]
    [InlineData("custom", "http://127.0.0.1:1234/v1", true)]
    [InlineData("local", "", true)]
    public void A_paused_online_AI_chat_stays_off_and_a_model_on_this_PC_keeps_working(string provider, string address, bool on)
    {
        var s = Paused(provider);
        s.Ai.BaseUrl = address;
        s.AcceptUpdates(true);
        Assert.Equal(on, s.Ai.Enabled);
        Assert.Equal(provider, s.Ai.Provider);
    }

    [Fact]
    public void Declining_and_explicit_master_resume_preserve_unrelated_choices()
    {
        var s = Paused("anthropic");
        s.AcceptUpdates(false);
        Assert.True(s.Privacy.UpdateAsked && !s.Privacy.UpdateCheck);
        Assert.False(s.Privacy.NetworkAllowed);
        s.Privacy.NetworkAllowed = true;
        s.AcceptUpdates(true);
        s.AcceptLyrics(true);
        Assert.True(s.Privacy.WeatherEnabled && s.Privacy.UpdateCheck && s.Privacy.LyricsEnabled && s.Ai.Enabled);
    }
}
