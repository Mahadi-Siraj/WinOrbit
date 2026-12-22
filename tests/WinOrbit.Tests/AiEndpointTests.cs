using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class AiEndpointTests
{
    [Theory]
    [InlineData("https://other.invalid/v1")]
    [InlineData("https://api.invalid/V1")]
    [InlineData("https://api.invalid:8443/v1")]
    [InlineData("https://api.invalid/v1/team")]
    public void Custom_credentials_are_separate_for_each_destination(string other)
    {
        var target = AiEndpoint.KeyTarget("custom", "https://API.invalid:443/v1/");
        Assert.NotNull(target);
        Assert.NotEqual("WinOrbit/AI/custom", target);
        Assert.Equal(target, AiEndpoint.KeyTarget("custom", "https://api.invalid/v1"));
        Assert.NotEqual(target, AiEndpoint.KeyTarget("custom", other));
    }

    [Theory]
    [InlineData("local", "https://example.invalid/v1")]
    [InlineData("local", "http://localhost.example.invalid/v1")]
    [InlineData("custom", "http://example.invalid/v1")]
    [InlineData("custom", "https://example.invalid/v1?key=example")]
    [InlineData("custom", "https://example.invalid/v1#fragment")]
    [InlineData("custom", "https://name:password@example.invalid/v1")]
    [InlineData("custom", "")]
    public void Invalid_address_cannot_use_a_key(string provider, string address)
    {
        Assert.NotNull(AiEndpoint.Problem(provider, address));
        Assert.Null(AiEndpoint.KeyTarget(provider, address));
    }

    [Fact]
    public void Local_does_not_read_a_key_and_fixed_services_keep_their_names()
    {
        Assert.Null(AiEndpoint.Problem("local", "http://[::1]:1234/v1"));
        Assert.Null(AiEndpoint.KeyTarget("local", "http://localhost/v1"));
        Assert.Equal("WinOrbit/AI/openai", AiEndpoint.KeyTarget("openai", AiChat.Provider("openai").DefaultBase));
        Assert.Equal("WinOrbit/AI/anthropic", AiEndpoint.KeyTarget("anthropic", AiChat.Provider("anthropic").DefaultBase));
    }

    [Fact]
    public void Clear_invalidates_old_model_results_even_when_switching_back()
    {
        var chat = new AiChat();
        var original = chat.ModelListToken;
        chat.Clear();
        var next = chat.ModelListToken;
        chat.Clear();
        Assert.True(original.IsCancellationRequested);
        Assert.True(next.IsCancellationRequested);
        Assert.False(chat.ModelListToken.IsCancellationRequested);
    }

    [Fact]
    public void Next_request_skips_failed_stopped_and_empty_pairs()
    {
        var history = AiChat.History([
            new() { FromUser = true, Text = "Hello" }, new() { FromUser = false, Text = "Hi" },
            new() { FromUser = true, Text = "Stopped" }, new() { FromUser = false, Text = "Partial", Failed = true },
            new() { FromUser = true, Text = "No answer" }, new() { FromUser = false },
            new() { FromUser = true, Text = "Next" }, new() { FromUser = false }
        ]);
        Assert.Equal([(true, "Hello"), (false, "Hi"), (true, "Next")], history);
    }
}
