using System.IO;
using System.Text;
using System.Text.Json;
using WinOrbit.Core;

namespace WinOrbit.Services;

/// <summary>One reply from an AI coding tool and the tokens it used.</summary>
public sealed record UsageEntry(DateTime At, string Model, long Input, long Output, long CacheWrite, long CacheRead, string Project)
{
    /// <summary>Everything the model processed for this reply, cache reads included.</summary>
    public long Total => Input + Output + CacheWrite + CacheRead;
    /// <summary>The new tokens (not read back from the cache).</summary>
    public long Fresh => Input + Output + CacheWrite;
}

/// <summary>One of Claude's 5-hour usage windows.</summary>
public sealed record UsageBlock(DateTime Start, DateTime End, DateTime LastAt, long Tokens, long Fresh, int Replies, bool Active);

/// <summary>What the Usage tab shows.</summary>
public sealed class UsageSummary
{
    public UsageBlock? Current { get; init; }
    /// <summary>The largest finished 5-hour window in the last 30 days (0 when there is none yet).</summary>
    public long Busiest { get; init; }
    public long Today { get; init; }
    public int TodayReplies { get; init; }
    /// <summary>Tokens per day for the last seven days, oldest first; the last one is today.</summary>
    public long[] Days { get; init; } = new long[7];
    /// <summary>Today's tokens by model family (Opus, Sonnet, Haiku…), largest first.</summary>
    public IReadOnlyList<(string Model, long Tokens)> Models { get; init; } = Array.Empty<(string, long)>();
    /// <summary>Today's tokens by project folder name, largest first.</summary>
    public IReadOnlyList<(string Project, long Tokens)> Projects { get; init; } = Array.Empty<(string, long)>();
    public DateTime? LastAt { get; init; }
    public bool Any => LastAt is not null;
}

/// <summary>
/// The AI usage meter (opt-in, off by default): how much Claude Code has used, read from the session files Claude Code
/// itself keeps on this PC (<c>%USERPROFILE%\.claude\projects\…\*.jsonl</c>). Only each reply's time, model, token
/// counts and project folder name are taken; the conversation itself is skipped. Nothing is sent anywhere and nothing
/// is saved. Files are read from where the last read stopped, and only while the Usage tab is open (Windows reports new
/// writes); files untouched for a month are never opened.
/// </summary>
public sealed class AiUsage : IDisposable
{
    public static readonly TimeSpan Window = TimeSpan.FromHours(5);
    private static readonly TimeSpan Keep = TimeSpan.FromDays(31);

    private readonly object _gate = new();
    private readonly SemaphoreSlim _scan = new(1, 1);
    private readonly Dictionary<string, long> _offsets = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTime> _seen = new();
    private readonly List<UsageEntry> _entries = new();
    private readonly List<FileSystemWatcher> _watchers = new();
    private System.Threading.Timer? _debounce;

    /// <summary>New usage was read (raised on a worker thread).</summary>
    public event Action? Changed;

    /// <summary>Whether the first read has finished.</summary>
    public bool Ready { get; private set; }

    /// <summary>Where Claude Code keeps its session files: its default folder, the newer XDG one, and CLAUDE_CONFIG_DIR.</summary>
    public static IEnumerable<string> Roots()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var list = new List<string> { Path.Combine(home, ".claude", "projects"), Path.Combine(home, ".config", "claude", "projects") };
        foreach (var dir in (Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") ?? "").Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            list.Add(Path.Combine(dir, "projects"));
        return list.Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists);
    }

    /// <summary>Whether Claude Code has left any session files on this PC.</summary>
    public static bool Found => Roots().Any();

    /// <summary>Read what was written since the last read (the first time: the last month).</summary>
    public async Task RefreshAsync()
    {
        await _scan.WaitAsync().ConfigureAwait(false);
        try
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var added = await Task.Run(Scan).ConfigureAwait(false);
            var first = !Ready;
            if (first) Log.Info($"AI usage: read {added} replies in {clock.ElapsedMilliseconds} ms");
            Ready = true;
            if (added > 0 || first) Changed?.Invoke();
        }
        catch (Exception ex) { Log.Warn("AI usage: " + ex.GetType().Name); }
        finally { _scan.Release(); }
    }

    private int Scan()
    {
        var since = DateTime.UtcNow - Keep;
        var added = 0;
        foreach (var root in Roots())
        {
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(root, "*.jsonl", SearchOption.AllDirectories).ToList(); }
            catch (Exception ex) { Log.Warn("AI usage: can't list " + ex.GetType().Name); continue; }
            foreach (var path in files)
            {
                try
                {
                    var info = new FileInfo(path);
                    if (info.LastWriteTimeUtc < since) continue;
                    _offsets.TryGetValue(path, out var from);
                    if (info.Length < from) from = 0;          // rewritten: read again (repeats are recognised)
                    if (info.Length == from) continue;
                    _offsets[path] = ReadFrom(path, from, ref added);
                }
                catch (IOException) { }                         // being written this instant: next time
                catch (UnauthorizedAccessException) { }
            }
        }
        lock (_gate)
        {
            _entries.RemoveAll(e => e.At < since);
            foreach (var old in _seen.Where(s => s.Value < since).Select(s => s.Key).ToList()) _seen.Remove(old);
        }
        return added;
    }

    private static readonly byte[] UsageMark = Encoding.UTF8.GetBytes("\"usage\"");
    private static readonly byte[] AssistantMark = Encoding.UTF8.GetBytes("\"assistant\"");

    /// <summary>Reads whole lines from <paramref name="from"/> on and returns where the next read starts (after the last full line).</summary>
    private long ReadFrom(string path, long from, ref int added)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
        fs.Seek(from, SeekOrigin.Begin);
        var buffer = new byte[1 << 20];
        var carry = new MemoryStream();
        var pos = from;
        var consumed = from;
        int n;
        while ((n = fs.Read(buffer, 0, buffer.Length)) > 0)
        {
            var start = 0;
            for (var i = 0; i < n; i++)
            {
                if (buffer[i] != (byte)'\n') continue;
                ReadOnlySpan<byte> line;
                if (carry.Length > 0)
                {
                    carry.Write(buffer, start, i - start);
                    line = carry.GetBuffer().AsSpan(0, (int)carry.Length);
                }
                else line = buffer.AsSpan(start, i - start);
                if (Take(line)) added++;
                carry.SetLength(0);
                start = i + 1;
                consumed = pos + i + 1;
            }
            if (start < n)
            {
                if (carry.Length + (n - start) > 64 << 20) carry.SetLength(0);   // a 64 MB "line" is not a usage record
                else carry.Write(buffer, start, n - start);
            }
            pos += n;
        }
        return consumed;
    }

    private bool Take(ReadOnlySpan<byte> line)
    {
        // Almost every line is conversation, tool output or bookkeeping: skip those without parsing them.
        if (line.IndexOf(UsageMark) < 0 || line.IndexOf(AssistantMark) < 0) return false;
        var parsed = ParseLine(line);
        if (parsed is not { } p || p.Entry.At < DateTime.UtcNow - Keep) return false;
        lock (_gate)
        {
            if (p.Key is not null && !_seen.TryAdd(p.Key, p.Entry.At)) return false;
            _entries.Add(p.Entry);
        }
        return true;
    }

    /// <summary>
    /// One line of a Claude Code session file as a usage entry, with the key that recognises the same reply written
    /// again (message id and request id). Null for anything that isn't a reply with usage, and for Claude Code's own
    /// placeholder replies (model "&lt;synthetic&gt;", which use nothing).
    /// </summary>
    internal static (string? Key, UsageEntry Entry)? ParseLine(ReadOnlySpan<byte> line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line.ToArray());
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("type", out var type) || type.GetString() != "assistant") return null;
            if (!root.TryGetProperty("message", out var msg) || msg.ValueKind != JsonValueKind.Object) return null;
            if (!msg.TryGetProperty("usage", out var usage) || usage.ValueKind != JsonValueKind.Object) return null;
            var model = msg.Text("model") ?? "";
            if (model.Length == 0 || model.StartsWith('<')) return null;
            if (!root.TryGetProperty("timestamp", out var ts) || ts.ValueKind != JsonValueKind.String || !DateTime.TryParse(ts.GetString(), null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var at)) return null;
            static long N(JsonElement u, string name) => u.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var x) ? Math.Max(0, x) : 0;
            var entry = new UsageEntry(at, model, N(usage, "input_tokens"), N(usage, "output_tokens"), N(usage, "cache_creation_input_tokens"), N(usage, "cache_read_input_tokens"),
                root.TryGetProperty("cwd", out var cwd) && cwd.ValueKind == JsonValueKind.String ? Folder(cwd.GetString()) : "");
            if (entry.Total == 0) return null;
            var id = msg.TryGetProperty("id", out var mid) && mid.ValueKind == JsonValueKind.String ? mid.GetString() : null;
            var req = root.TryGetProperty("requestId", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString() : null;
            return (id is null && req is null ? null : $"{id}:{req}", entry);
        }
        catch (JsonException) { return null; }
    }

    /// <summary>A project folder's own name (never the full path).</summary>
    internal static string Folder(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "";
        var trimmed = path.TrimEnd('\\', '/');
        var i = trimmed.LastIndexOfAny(new[] { '\\', '/' });
        return i >= 0 ? trimmed[(i + 1)..] : trimmed;
    }

    /// <summary>"claude-opus-5-5" → "Opus", "claude-3-5-haiku-20241022" → "Haiku"; anything else keeps its name.</summary>
    internal static string Family(string model)
    {
        foreach (var f in new[] { "Opus", "Sonnet", "Haiku", "Fable" })
            if (model.Contains(f, StringComparison.OrdinalIgnoreCase)) return f;
        return model;
    }

    /// <summary>
    /// Claude's 5-hour windows, the way Claude counts them: a window starts on the hour of the first reply after the
    /// last window ended (or after five hours of silence) and lasts five hours. The one still running at
    /// <paramref name="now"/> is active.
    /// </summary>
    internal static List<UsageBlock> Blocks(IEnumerable<UsageEntry> entries, DateTime now)
    {
        var blocks = new List<UsageBlock>();
        DateTime start = default, last = default;
        long tokens = 0, fresh = 0;
        var replies = 0;
        var open = false;
        void Close() { if (open) blocks.Add(new UsageBlock(start, start + Window, last, tokens, fresh, replies, now < start + Window && now - last < Window)); }
        foreach (var e in entries.OrderBy(e => e.At))
        {
            if (!open || e.At >= start + Window || e.At - last >= Window)
            {
                Close();
                start = new DateTime(e.At.Year, e.At.Month, e.At.Day, e.At.Hour, 0, 0, e.At.Kind);
                tokens = fresh = 0;
                replies = 0;
                open = true;
            }
            tokens += e.Total;
            fresh += e.Fresh;
            replies++;
            last = e.At;
        }
        Close();
        return blocks;
    }

    /// <summary>Everything the tab shows, worked out from the entries at <paramref name="nowUtc"/>; days are local days.</summary>
    internal static UsageSummary Summarize(IReadOnlyCollection<UsageEntry> entries, DateTime nowUtc, TimeZoneInfo zone)
    {
        var blocks = Blocks(entries, nowUtc);
        var current = blocks.LastOrDefault(b => b.Active);
        var busiest = blocks.Where(b => !b.Active && b.Start >= nowUtc.AddDays(-30)).Select(b => b.Tokens).DefaultIfEmpty(0).Max();
        var today = TimeZoneInfo.ConvertTimeFromUtc(nowUtc, zone).Date;
        DateTime Local(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(utc, zone);
        var days = new long[7];
        foreach (var e in entries)
        {
            var ago = (today - Local(e.At).Date).Days;
            if (ago is >= 0 and < 7) days[6 - ago] += e.Total;
        }
        var todays = entries.Where(e => Local(e.At).Date == today).ToList();
        return new UsageSummary
        {
            Current = current,
            Busiest = busiest,
            Today = todays.Sum(e => e.Total),
            TodayReplies = todays.Count,
            Days = days,
            Models = todays.GroupBy(e => Family(e.Model)).Select(g => (g.Key, g.Sum(e => e.Total))).OrderByDescending(x => x.Item2).ToList(),
            Projects = todays.Where(e => e.Project.Length > 0).GroupBy(e => e.Project, StringComparer.OrdinalIgnoreCase).Select(g => (g.Key, g.Sum(e => e.Total))).OrderByDescending(x => x.Item2).ToList(),
            LastAt = entries.Count > 0 ? entries.Max(e => e.At) : null,
        };
    }

    public UsageSummary Summary()
    {
        List<UsageEntry> copy;
        lock (_gate) copy = _entries.ToList();
        return Summarize(copy, DateTime.UtcNow, TimeZoneInfo.Local);
    }

    /// <summary>12 → "12", 12 345 → "12.3K", 4 560 000 → "4.56M", 1.2e9 → "1.2B".</summary>
    internal static string Tokens(long n) => n switch
    {
        < 1_000 => n.ToString(System.Globalization.CultureInfo.InvariantCulture),
        < 1_000_000 => Short(n / 1e3) + "K",
        < 1_000_000_000 => Short(n / 1e6) + "M",
        _ => Short(n / 1e9) + "B",
    };

    private static string Short(double v) => v.ToString(v < 10 ? "0.##" : v < 100 ? "0.#" : "0", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>"2 h 14 min", "38 min", "under a minute".</summary>
    internal static string Left(TimeSpan t)
    {
        if (t <= TimeSpan.FromMinutes(1)) return Lang.T("under a minute");
        return Fmt.Length((int)Math.Ceiling(t.TotalMinutes));
    }

    private long _waitsSince;

    /// <summary>Follow new writes while someone is looking (the Usage tab is open); stop when they aren't.</summary>
    public void Watch(bool on)
    {
        foreach (var w in _watchers) w.Dispose();
        _watchers.Clear();
        if (!on) return;
        foreach (var root in Roots())
        {
            try
            {
                var w = new FileSystemWatcher(root, "*.jsonl") { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName, InternalBufferSize = 64 * 1024 };
                w.Changed += (_, _) => Soon();
                w.Created += (_, _) => Soon();
                w.EnableRaisingEvents = true;
                _watchers.Add(w);
            }
            catch (Exception ex) { Log.Warn("AI usage: can't watch " + ex.GetType().Name); }
        }
    }

    /// <summary>Claude Code writes several lines per reply: wait for a quiet second, then read once. Several busy sessions never leave one, so five seconds are the most it waits.</summary>
    private void Soon()
    {
        lock (_watchers)   // every folder's watcher calls from a thread of its own
        {
            if (_waitsSince == 0) _waitsSince = Environment.TickCount64;
            _debounce ??= new System.Threading.Timer(_ => { lock (_watchers) _waitsSince = 0; _ = RefreshAsync(); });
            _debounce.Change(WaitFor(Environment.TickCount64 - _waitsSince), Timeout.Infinite);
        }
    }

    internal static long WaitFor(long waited) => Math.Clamp(5000 - waited, 0, 1200);

    public void Dispose()
    {
        Watch(false);
        _debounce?.Dispose();
    }
}
