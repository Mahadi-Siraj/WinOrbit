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
    public void Next_request_keeps_stopped_and_broken_off_answers_and_skips_empty_pairs()
    {
        var history = AiChat.History([
            new() { FromUser = true, Text = "Hello" }, new() { FromUser = false, Text = "Hi" },
            new() { FromUser = true, Text = "Long story" }, new() { FromUser = false, Text = "Once upon ", Failed = true, Stopped = true },
            new() { FromUser = true, Text = "Another" }, new() { FromUser = false, Text = "There was", Failed = true },
            new() { FromUser = true, Text = "No answer" }, new() { FromUser = false },
            new() { FromUser = true, Text = "Next" }, new() { FromUser = false }
        ], userRuns: true);
        Assert.Equal([(true, "Hello"), (false, "Hi"),
            (true, "Long story"), (false, "Once upon\n\n[The user stopped this answer here.]"),
            (true, "Another"), (false, "There was\n\n[An error cut this answer off here.]"), (true, "Next")], history);
    }

    [Fact]
    public void A_question_the_service_refused_is_not_sent_again()
    {
        // Too long, or against its rules: sending it along again would make every later message fail too.
        var history = AiChat.History([
            new() { FromUser = true, Text = "Far too long" }, new() { FromUser = false, Failed = true, Note = "Too long." },
            new() { FromUser = true, Text = "Short" }, new() { FromUser = false }
        ], userRuns: true);
        Assert.Equal([(true, "Short")], history);
    }

    [Theory]
    [InlineData("anthropic", true)]
    [InlineData("openai", true)]
    [InlineData("local", false)]
    [InlineData("custom", false)]
    public void A_question_stopped_before_any_text_stays_only_where_the_message_order_allows_it(string provider, bool kept)
    {
        var history = AiChat.History([
            new() { FromUser = true, Text = "Quick one" }, new() { FromUser = false, Text = "  ", Failed = true, Stopped = true },
            new() { FromUser = true, Text = "Next" }, new() { FromUser = false }
        ], AiChat.TakesUserRuns(provider));
        Assert.Equal(kept ? [(true, "Quick one"), (true, "Next")] : [(true, "Next")], history);
    }
}
