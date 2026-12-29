using System.Text.Json;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class AiGateTests
{
    [Theory]
    [InlineData("http://127.0.0.1:11434/v1/chat/completions", true, false, true)]    // a model on this PC: the AI switch alone
    [InlineData("http://localhost:1234/v1/models", true, false, true)]
    [InlineData("http://[::1]:11434/v1/models", true, false, true)]
    [InlineData("https://api.anthropic.com/v1/messages", true, true, true)]
    [InlineData("https://api.anthropic.com/v1/messages", true, false, false)]          // online needs the network switch too
    [InlineData("http://example.com/v1/chat/completions", true, true, false)]          // and https
    [InlineData("http://127.0.0.1:11434/v1/models", false, true, false)]              // nothing at all while AI chat is off
    [InlineData("ftp://127.0.0.1/x", true, true, false)]
    public void Ai_requests_follow_the_switches(string url, bool ai, bool network, bool allowed)
    {
        Assert.Equal(allowed, NetworkGate.AiRefusal(new Uri(url), ai, network) is null);
    }

    [Fact]
    public void Only_the_key_and_version_headers_may_be_sent()
    {
        Assert.Equal(new[] { "Authorization", "x-api-key", "anthropic-version", "anthropic-beta" }, NetworkGate.AiHeaders);
    }

    [Fact]
    public void A_lookalike_host_is_not_this_pc()
    {
        Assert.False(NetworkGate.IsLoopback(new Uri("https://127.0.0.1.example.com/v1")));
        Assert.False(NetworkGate.IsLoopback(new Uri("https://localhost.attacker.net/v1")));
    }
}

public class AiChatWireTests
{
    private static readonly (bool, string)[] History = { (true, "Hi"), (false, "Hello!"), (true, "2+2?") };

    [Fact]
    public void Claude_requests_stream_with_the_system_prompt_apart_and_fallbacks_on()
    {
        using var doc = JsonDocument.Parse(AiChat.AnthropicBody("claude-opus-5-5", History));
        var r = doc.RootElement;
        Assert.Equal("claude-opus-5-5", r.GetProperty("model").GetString());
        Assert.True(r.GetProperty("stream").GetBoolean());
        Assert.Equal(AiChat.System, r.GetProperty("system").GetString());
        Assert.Equal("default", r.GetProperty("fallbacks").GetString());
        var m = r.GetProperty("messages");
        Assert.Equal(3, m.GetArrayLength());
        Assert.Equal("assistant", m[1].GetProperty("role").GetString());
        Assert.False(r.TryGetProperty("temperature", out _));   // refused by API version 2026-10-21
        // Older models don't take fallbacks.
        using var old = JsonDocument.Parse(AiChat.AnthropicBody("claude-haiku-4-5", History));
        Assert.False(old.RootElement.TryGetProperty("fallbacks", out _));
    }

    [Fact]
    public void OpenAi_style_requests_put_the_system_prompt_first()
    {
        using var doc = JsonDocument.Parse(AiChat.OpenAiBody("llama3.2", History));
        var m = doc.RootElement.GetProperty("messages");
        Assert.Equal(4, m.GetArrayLength());
        Assert.Equal("system", m[0].GetProperty("role").GetString());
        Assert.Equal("2+2?", m[3].GetProperty("content").GetString());
        Assert.True(doc.RootElement.GetProperty("stream").GetBoolean());
    }

    [Fact]
    public void A_Claude_stream_reads_into_text_a_stop_reason_and_the_end()
    {
        var events = new[]
        {
            """{"type":"message_start","message":{"id":"msg_1","type":"message"}}""",
            """{"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}""",
            """{"type":"ping"}""",
            """{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"Hel"}}""",
            """{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"lo"}}""",
            """{"type":"content_block_delta","index":0,"delta":{"type":"thinking_delta","thinking":"secret"}}""",
            """{"type":"message_delta","delta":{"stop_reason":"max_tokens"},"usage":{"output_tokens":12}}""",
            """{"type":"message_stop"}""",
        };
        var text = "";
        string? stop = null;
        var done = false;
        foreach (var e in events)
        {
            var d = AiChat.ReadEvent(true, e);
            text += d.Text;
            stop ??= d.Stop;
            done |= d.Done;
        }
        Assert.Equal("Hello", text);
        Assert.Equal("max_tokens", stop);
        Assert.True(done);
        Assert.Equal("The answer was cut off at its length limit.", AiChat.StopNote(stop!));
        Assert.Equal("The model declined to answer this.", AiChat.StopNote("refusal"));
        Assert.Equal("", AiChat.StopNote("end_turn"));
    }

    [Fact]
    public void An_error_in_the_middle_of_a_stream_ends_it_with_the_services_words()
    {
        var d = AiChat.ReadEvent(true, """{"type":"error","error":{"type":"overloaded_error","message":"Overloaded"}}""");
        Assert.True(d.Done);
        Assert.Equal("Overloaded", d.Error);
    }

    [Fact]
    public void An_OpenAi_style_stream_reads_into_text_and_ends_at_done()
    {
        Assert.Equal("Hi", AiChat.ReadEvent(false, """{"choices":[{"index":0,"delta":{"content":"Hi"}}]}""").Text);
        Assert.Equal("length", AiChat.ReadEvent(false, """{"choices":[{"index":0,"delta":{},"finish_reason":"length"}]}""").Stop);
        Assert.True(AiChat.ReadEvent(false, "[DONE]").Done);
        Assert.Equal("", AiChat.ReadEvent(false, "not json").Text);
        Assert.Equal("model not found", AiChat.ReadEvent(false, """{"error":{"message":"model not found"}}""").Error);
    }

    [Fact]
    public void Model_lists_read_from_both_shapes()
    {
        Assert.Equal(new[] { "llama3.2", "qwen3" }, AiChat.ParseModels("""{"object":"list","data":[{"id":"llama3.2"},{"id":"qwen3"}]}"""));
        Assert.Equal(new[] { "mistral:latest" }, AiChat.ParseModels("""{"models":[{"name":"mistral:latest"}]}"""));
        Assert.Equal(["a/one", "b/two"], AiChat.ParseModels("""[{"id":"a/one"},{"id":"b/two"},3]"""));   // a bare list, as some services send
        foreach (var other in new[] { "<html>", "5", """{"data":[{"id":"cut""" }) Assert.Throws<AiException>(() => AiChat.ParseModels(other));
        Assert.Contains("no credit", AiChat.Friendly(400, """[{"error":{"message":"no credit"}}]""", "X"));
        Assert.DoesNotContain("said", AiChat.Friendly(400, "[]", "X"));
    }

    [Theory]
    [InlineData(401, "Claude didn't accept the key")]
    [InlineData(429, "reached your limit")]
    [InlineData(529, "busy right now")]
    [InlineData(404, "doesn't know that model")]
    public void Http_errors_read_as_plain_words(int status, string expected)
    {
        Assert.Contains(expected, AiChat.Friendly(status, """{"type":"error","error":{"type":"x","message":"details"}}""", "Claude"));
    }

    [Fact]
    public async Task An_answer_is_read_line_by_line_and_an_endless_line_is_cut_off()
    {
        var long1 = new string('x', 9000);
        var lines = new List<string>();
        await foreach (var line in AiChat.Lines(new System.IO.StringReader($"data: a\r\n\n{long1}\nlast"))) lines.Add(line);
        Assert.Equal(["data: a", "", long1, "last"], lines);
        await Assert.ThrowsAsync<AiException>(async () => { await foreach (var _ in AiChat.Lines(new System.IO.StringReader(new string('x', AiChat.MostText + 5000)))) { } });
    }

    [Fact]
    public void The_services_own_message_is_added_but_never_for_a_bad_key()
    {
        Assert.Contains("It said: model 'x' not found", AiChat.Friendly(404, """{"error":{"message":"model 'x' not found"}}""", "Ollama"));
        Assert.DoesNotContain("It said", AiChat.Friendly(401, """{"error":{"message":"invalid x-api-key sk-ant-123"}}""", "Claude"));
    }
}
