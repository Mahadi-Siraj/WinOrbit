using System.IO;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using WinOrbit.Core;
using WinOrbit.Interop;

namespace WinOrbit.Services;

/// <summary>A model service the AI chat can talk to.</summary>
public sealed record AiProvider(string Id, string Name, string DefaultBase, string DefaultModel, bool NeedsKey, bool Anthropic, string KeyHint);

/// <summary>One message in the chat. The assistant's text grows while it streams.</summary>
public sealed class AiTurn
{
    public required bool FromUser { get; init; }
    public string Text { get; set; } = "";
    /// <summary>Why the answer stopped short, in plain words (or empty).</summary>
    public string Note { get; set; } = "";
    /// <summary>The answer was stopped or ended in an error (it may still have some text).</summary>
    public bool Failed { get; set; }
    /// <summary>It ended because the user stopped it.</summary>
    public bool Stopped { get; set; }
}

/// <summary>
/// The island's AI chat (opt-in): the conversation, kept in memory only, and the two wire formats that cover almost
/// every model, the OpenAI-style <c>/chat/completions</c> (Ollama, LM Studio, llama.cpp, OpenAI and many others) and
/// Anthropic's <c>/v1/messages</c>, both streamed. Every request goes through <see cref="NetworkGate.SendAiAsync"/>.
/// The answer is shown as plain text: nothing in it is opened, run or followed.
/// </summary>
public sealed class AiChat
{
    public static readonly AiProvider[] Providers =
    {
        new("local", Lang.T("A model on this PC (Ollama, LM Studio…)"), "http://127.0.0.1:11434/v1", "", false, false, ""),
        new("anthropic", Lang.T("Claude (Anthropic)"), "https://api.anthropic.com/v1", "claude-opus-5-5", true, true, Lang.T("Starts with sk-ant-. Create one at console.anthropic.com › API keys.")),
        new("openai", "OpenAI", "https://api.openai.com/v1", "", true, false, Lang.T("Starts with sk-. Create one at platform.openai.com › API keys.")),
        new("custom", Lang.T("Another service (OpenAI-compatible)"), "", "", false, false, Lang.T("Only if the service asks for one.")),
    };

    internal const string AnthropicVersion = "2026-10-21";
    internal const int MaxTurns = 40;
    internal const string System = "You are a helpful assistant inside WinOrbit, a small panel at the top of the user's Windows screen. "
        + "Answer briefly and clearly. Write plain text without Markdown (no asterisks, hashes or tables), because the panel shows text as it is.";

    private readonly List<AiTurn> _turns = new();
    private CancellationTokenSource? _cts;

    public IReadOnlyList<AiTurn> Turns => _turns;
    public bool Busy => _cts is not null;
    /// <summary>Something in the conversation changed (a new turn, more text, done). Raised on the caller's thread.</summary>
    public event Action? Changed;
    internal event Action? RequestFailed;

    private static AiChatSettings S => Hub.Settings.Ai;

    public static AiProvider Provider(string id) => Providers.FirstOrDefault(p => p.Id == id) ?? Providers[0];
    public static AiProvider Current => Provider(S.Provider);
    public static string BaseUrl => AddressOf(S);
    internal static string AddressOf(AiChatSettings s) =>
        (s.BaseUrl.Trim() is { Length: > 0 } b && Provider(s.Provider).Id is "local" or "custom" ? b : Provider(s.Provider).DefaultBase).TrimEnd('/');
    public static string Model => S.Model.Trim() is { Length: > 0 } m ? m : Current.DefaultModel;

    /// <summary>The Credential Manager entry that holds a provider's key.</summary>
    private static string? KeyTarget(string providerId) =>
        providerId == Current.Id ? AiEndpoint.KeyTarget(providerId, BaseUrl) : null;
    public static bool HasKey(string providerId) => KeyTarget(providerId) is { } target && Native.HasSecret(target);
    public static void SaveKey(string providerId, string key) { if (!Native.SaveSecret(KeyTarget(providerId) ?? throw new InvalidOperationException("Enter a valid service address first."), "WinOrbit AI chat", key.Trim())) throw new InvalidOperationException("Windows didn't save the key."); }
    public static void ForgetKey(string providerId) { if (KeyTarget(providerId) is { } target) Native.DeleteSecret(target); }

    /// <summary>What's missing before the chat can work, in plain words, or null when it's ready.</summary>
    public static string? NotReady()
    {
        if (!S.Enabled) return Lang.T("AI chat is off. Turn it on in Settings › Dynamic Island › AI chat.");
        var p = Current;
        if (BaseUrl.Length == 0) return Lang.T("Enter the service's address in Settings › Dynamic Island › AI chat.");
        if (AiEndpoint.Problem(p.Id, BaseUrl) is { } problem) return problem;
        var uri = new Uri(BaseUrl);
        if (NetworkGate.AiRefusal(uri, true, Hub.Settings.Privacy.NetworkAllowed) is { } why) return why;
        if (p.NeedsKey && !HasKey(p.Id)) return Lang.F($"Add your {p.Name} key in Settings › Dynamic Island › AI chat.");
        if (Model.Length == 0) return Lang.T("Choose a model in Settings › Dynamic Island › AI chat.");
        return null;
    }

    private CancellationTokenSource _modelList = new();
    internal CancellationToken ModelListToken => _modelList.Token;

    internal void CancelRequests()
    {
        var old = _modelList;
        _modelList = new();
        old.Cancel();
        old.Dispose();
        Stop();
    }

    public void Clear()
    {
        CancelRequests();
        _turns.Clear();
        Changed?.Invoke();
    }

    public void Stop() => _cts?.Cancel();

    /// <summary>Asks the model. The answer streams into a new assistant turn; errors end up in that turn's note.</summary>
    public async Task SendAsync(string text)
    {
        text = text.Trim();
        if (text.Length == 0 || Busy) return;
        _turns.Add(new AiTurn { FromUser = true, Text = text });
        var answer = new AiTurn { FromUser = false };
        _turns.Add(answer);
        while (_turns.Count > MaxTurns) _turns.RemoveAt(0);
        var attempted = false;
        _cts = new CancellationTokenSource();
        Changed?.Invoke();
        try
        {
            if (NotReady() is { } why) throw new AiException(why);
            attempted = true;
            await StreamAsync(answer, _cts.Token);
            if (answer.Text.Length == 0 && answer.Note.Length == 0) answer.Note = Lang.T("The model sent an empty answer.");
        }
        catch (OperationCanceledException) when (_cts.IsCancellationRequested) { answer.Failed = answer.Stopped = true; answer.Note = "Stopped."; }
        catch (AiException ex) { answer.Failed = true; answer.Note = ex.Message; }
        catch (Exception ex) { answer.Failed = true; answer.Note = Explain(ex); }
        finally
        {
            var failed = attempted && answer.Failed && !_cts.IsCancellationRequested;
            _cts.Dispose();
            _cts = null;
            Changed?.Invoke();
            if (failed) RequestFailed?.Invoke();
        }
    }

    /// <summary>
    /// What the model is told of the conversation so far. Turns are added and evicted in pairs. An answer that was
    /// stopped or broke off stays in, marked, so "go on" works. A question that got no text at all is left out: many
    /// models refuse two user messages in a row, and one that is too long would make every later request fail too.
    /// </summary>
    internal static List<(bool, string)> History(IReadOnlyList<AiTurn> turns)
    {
        var result = new List<(bool, string)>();
        for (int i = 0; i + 1 < turns.Count; i += 2)
        {
            var reply = turns[i + 1];
            bool pending = i + 2 == turns.Count, silent = string.IsNullOrWhiteSpace(reply.Text);
            if (!pending && silent) continue;
            result.Add((true, turns[i].Text));
            if (pending) continue;
            result.Add((false, !reply.Failed ? reply.Text : reply.Text.TrimEnd()
                + (reply.Stopped ? "\n\n[The user stopped this answer here.]" : "\n\n[An error cut this answer off here.]")));
        }
        return result;
    }

    private async Task StreamAsync(AiTurn answer, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var p = Current;
        var history = History(_turns);
        var url = BaseUrl + (p.Anthropic ? "/messages" : "/chat/completions");
        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(p.Anthropic ? AnthropicBody(Model, history) : OpenAiBody(Model, history), Encoding.UTF8, "application/json"),
        };
        AddKey(req, p);
        using var resp = await Hub.Net.SendAiAsync(req, "AI chat", ct);
        if (!resp.IsSuccessStatusCode)
        {
            var body = await ReadSome(resp, ct);
            throw new AiException(Friendly((int)resp.StatusCode, body, p.Name));
        }
        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var last = DateTime.UtcNow;
        await foreach (var line in Lines(reader, ct))
        {
            ct.ThrowIfCancellationRequested();
            if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
            var d = ReadEvent(p.Anthropic, line[5..].Trim());
            if (d.Error is { } error) throw new AiException(error);
            if (d.Text.Length > 0)
            {
                answer.Text += d.Text;
                if (answer.Text.Length > MostText) throw new AiException("The answer got too long, so WinOrbit stopped it.");
                // At most 20 redraws a second, however fast the model writes.
                if ((DateTime.UtcNow - last).TotalMilliseconds >= 50) { last = DateTime.UtcNow; Changed?.Invoke(); }
            }
            if (d.Stop is { } stop) answer.Note = StopNote(stop);
            if (d.Done) break;
        }
    }

    internal const int MostText = 1_000_000;

    /// <summary>The lines of an answer as they arrive. A service that never ends its line is cut off instead of filling the memory.</summary>
    internal static async IAsyncEnumerable<string> Lines(TextReader reader, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        var part = new char[4096];
        var line = new StringBuilder();
        int n;
        while ((n = await reader.ReadAsync(part.AsMemory(), ct)) > 0)
        {
            var from = 0;
            for (var i = 0; i < n; i++)
            {
                if (part[i] != '\n') continue;
                yield return line.Append(part, from, i - from).ToString().TrimEnd('\r');
                line.Clear();
                from = i + 1;
            }
            if (line.Append(part, from, n - from).Length > MostText) throw new AiException("The AI service sent an answer WinOrbit can’t read.");
        }
        if (line.Length > 0) yield return line.ToString();
    }

    private static void AddKey(HttpRequestMessage req, AiProvider p)
    {
        var key = KeyTarget(p.Id) is { } target ? Native.ReadSecret(target) : null;
        if (p.Anthropic)
        {
            req.Headers.TryAddWithoutValidation("x-api-key", key ?? "");
            req.Headers.TryAddWithoutValidation("anthropic-version", AnthropicVersion);
            if (UsesFallbacks(Model)) req.Headers.TryAddWithoutValidation("anthropic-beta", "server-side-fallback-2026-07-01");
        }
        else if (!string.IsNullOrEmpty(key)) req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + key);
    }

    /// <summary>The models the service offers, for the settings list. Empty when it can't be asked.</summary>
    public static async Task<List<string>> ModelsAsync(CancellationToken ct)
    {
        var p = Current;
        if (AiEndpoint.Problem(p.Id, BaseUrl) is { } problem) throw new AiException(problem);
        using var req = new HttpRequestMessage(HttpMethod.Get, BaseUrl + "/models");
        AddKey(req, p);
        using var resp = await Hub.Net.SendAiAsync(req, "AI chat: list models", ct);
        var body = await ReadSome(resp, ct, 4 * 1024 * 1024);
        if (!resp.IsSuccessStatusCode) throw new AiException(Friendly((int)resp.StatusCode, body, p.Name));
        return ParseModels(body);
    }

    private static async Task<string> ReadSome(HttpResponseMessage resp, CancellationToken ct, int max = 16 * 1024)
    {
        await using var s = await resp.Content.ReadAsStreamAsync(ct);
        var buffer = new byte[max];
        var n = 0;
        int read;
        while (n < max && (read = await s.ReadAsync(buffer.AsMemory(n, max - n), ct)) > 0) n += read;
        return Encoding.UTF8.GetString(buffer, 0, n);
    }

    // ------------------------------------------------------------------ the wire formats (tested in AiChatTests)

    /// <summary>Claude models that take server-side fallbacks: a declined answer is retried on a suitable model in the same call.</summary>
    internal static bool UsesFallbacks(string model) => model is "claude-opus-5-5" or "claude-sonnet-5-5" or "claude-fable-5-2" or "claude-fable-5-1" or "claude-opus-5";

    internal static string OpenAiBody(string model, IReadOnlyList<(bool FromUser, string Text)> history)
    {
        var messages = new List<object> { new Dictionary<string, string> { ["role"] = "system", ["content"] = System } };
        messages.AddRange(history.Select(t => new Dictionary<string, string> { ["role"] = t.FromUser ? "user" : "assistant", ["content"] = t.Text }));
        return JsonSerializer.Serialize(new Dictionary<string, object> { ["model"] = model, ["stream"] = true, ["messages"] = messages });
    }

    internal static string AnthropicBody(string model, IReadOnlyList<(bool FromUser, string Text)> history)
    {
        var body = new Dictionary<string, object>
        {
            ["model"] = model, ["max_tokens"] = 16000, ["stream"] = true, ["system"] = System,
            ["messages"] = history.Select(t => new Dictionary<string, string> { ["role"] = t.FromUser ? "user" : "assistant", ["content"] = t.Text }).ToList(),
        };
        if (UsesFallbacks(model)) body["fallbacks"] = "default";
        return JsonSerializer.Serialize(body);
    }

    internal readonly record struct AiDelta(string Text, bool Done, string? Stop, string? Error);

    /// <summary>One server-sent event's data: a piece of the answer, the end, why it stopped, or an error.</summary>
    internal static AiDelta ReadEvent(bool anthropic, string data)
    {
        if (data == "[DONE]") return new("", true, null, null);
        JsonDocument doc;
        try { doc = JsonDocument.Parse(data); } catch (JsonException) { return new("", false, null, null); }
        using (doc)
        {
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object) return new("", false, null, null);
            if (r.TryGetProperty("error", out var err)) return new("", true, null, ErrorText(err));
            if (anthropic)
            {
                var type = Str(r, "type");
                switch (type)
                {
                    case "content_block_delta" when r.TryGetProperty("delta", out var d) && Str(d, "type") == "text_delta":
                        return new(Str(d, "text"), false, null, null);
                    case "message_delta" when r.TryGetProperty("delta", out var md) && Str(md, "stop_reason") is { Length: > 0 } stop:
                        return new("", false, stop, null);
                    case "message_stop":
                        return new("", true, null, null);
                    default:
                        return new("", false, null, null);   // message_start, ping, thinking and the rest
                }
            }
            if (r.TryGetProperty("choices", out var choices) && choices.ValueKind == JsonValueKind.Array && choices.GetArrayLength() > 0)
            {
                var c = choices[0];
                var text = c.TryGetProperty("delta", out var delta) ? Str(delta, "content") : "";
                var finish = Str(c, "finish_reason");
                return new(text, false, finish.Length > 0 ? finish : null, null);
            }
            return new("", false, null, null);
        }
    }

    private static string Str(JsonElement e, string name) => e.Text(name) ?? "";

    private static string ErrorText(JsonElement err) => err.ValueKind == JsonValueKind.String ? err.GetString() ?? Lang.T("The service reported an error.")
        : Str(err, "message") is { Length: > 0 } m ? m : Lang.T("The service reported an error.");

    /// <summary>A short note when the answer ended for a reason other than finishing.</summary>
    internal static string StopNote(string stop) => stop switch
    {
        "max_tokens" or "length" => Lang.T("The answer was cut off at its length limit."),
        "refusal" or "content_filter" => Lang.T("The model declined to answer this."),
        _ => "",
    };

    /// <summary>The names in a service's list of models: an object with the list in it, or (some services) the bare list. Throws when it is neither.</summary>
    internal static List<string> ParseModels(string json)
    {
        var list = new List<string>();
        void Take(JsonElement from, string name)
        {
            foreach (var m in from.EnumerateArray())
                if (m.ValueKind == JsonValueKind.Object && Str(m, name) is { Length: > 0 } id) list.Add(id);
        }
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Array) { Take(root, "id"); if (list.Count == 0) Take(root, "name"); }
            else if (root.ValueKind != JsonValueKind.Object) throw new JsonException();
            else
            {
                if (root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array) Take(data, "id");
                if (root.TryGetProperty("models", out var models) && models.ValueKind == JsonValueKind.Array) Take(models, "name");   // Ollama's own /api/tags shape
            }
        }
        catch (JsonException) { throw new AiException(Lang.T("WinOrbit can't read the list this service sent. Check the address, or type the model's name.")); }
        return list.Distinct().Take(200).ToList();
    }

    /// <summary>An HTTP error in plain words, using the service's own message when it gives one.</summary>
    internal static string Friendly(int status, string body, string service)
    {
        var said = "";
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0) root = root[0];   // some services put the error in a list
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("error", out var e)) said = ErrorText(e);
        }
        catch (JsonException) { }   // a web page instead: the number says enough
        said = IslandPipe.Clean(said, 200);
        var plain = status switch
        {
            401 or 403 => Lang.F($"{service} didn't accept the key. Check it in Settings › Dynamic Island › AI chat."),
            404 => Lang.T("The service doesn't know that model or address. Check the model name and address in Settings."),
            408 or 504 => Lang.T("The service took too long to answer. Try again."),
            413 => Lang.T("The conversation is too long for this model. Start a new chat."),
            429 => Lang.F($"{service} says you've reached your limit for now (too many requests, or no credit left)."),
            529 or 503 => Lang.F($"{service} is busy right now. Try again in a moment."),
            >= 500 => Lang.F($"{service} had a problem ({status}). Try again in a moment."),
            _ => Lang.F($"{service} refused the request ({status})."),
        };
        return said.Length > 0 && status is not (401 or 403) ? Lang.F($"{plain} It said: {said}") : plain;
    }

    internal static bool IsLocal => Uri.TryCreate(BaseUrl, UriKind.Absolute, out var u) && NetworkGate.IsLoopback(u);

    private static string Explain(Exception ex)
    {
        var local = Uri.TryCreate(BaseUrl, UriKind.Absolute, out var u) && NetworkGate.IsLoopback(u);
        if (ex is InvalidOperationException) return ex.Message;
        if (ex is HttpRequestException { InnerException: SocketException } || ex is HttpRequestException { StatusCode: null } && local)
            return local ? Lang.F($"Nothing answers at {u!.Authority}. Is Ollama (or LM Studio) running?") : Lang.T("Couldn't reach the service. Check your internet connection.");
        if (ex is TaskCanceledException or OperationCanceledException) return local ? Lang.T("The model on this PC didn't answer in time (it may still be loading). Try again.") : Lang.T("The service didn't answer in time. Try again.");
        if (ex is HttpRequestException h) return Lang.F($"Couldn't reach the service: {IslandPipe.Clean(h.Message, 160)}");
        return Lang.F($"Something went wrong: {IslandPipe.Clean(ex.Message, 160)}");
    }
}

public sealed class AiException(string message) : Exception(message);
