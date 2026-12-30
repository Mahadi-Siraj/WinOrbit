using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using WinOrbit.Core;

namespace WinOrbit.Services;

/// <summary>
/// The ONLY place in WinOrbit that can open a network connection.
/// It refuses unless the user turned on the master network switch, sends no cookies,
/// no identifiers and no custom headers, and records every request in a ledger the user can read.
/// There is no telemetry, analytics or crash upload anywhere in the app. Update checks read the latest version
/// number only: "Check now" when clicked, and the automatic check (off by default) every 48 hours — see Services/Updates.cs.
/// The Microsoft Store version's checks are made by Windows' Store service; they still pass through here (ThroughWindowsAsync).
/// </summary>
public sealed class NetworkGate
{
    public sealed record Entry(DateTime When, string Host, string Purpose, string Result);

    private readonly Func<PrivacySettings> _privacy;
    private readonly Func<bool> _ai;
    private HttpClient? _client, _aiClient, _localAiClient;
    private readonly List<Entry> _ledger = new();

    public NetworkGate(Func<PrivacySettings> privacy, Func<bool>? aiChat = null) => (_privacy, _ai) = (privacy, aiChat ?? (() => false));

    /// <summary>The only headers an AI request may carry (its key and the API version); anything else is refused.</summary>
    internal static readonly string[] AiHeaders = { "Authorization", "x-api-key", "anthropic-version", "anthropic-beta" };

    /// <summary>
    /// Whether the AI chat may send to <paramref name="uri"/>: only while the AI switch is on; a model on this PC
    /// (127.0.0.1, ::1, localhost) needs nothing more, anything else also needs the network switch and HTTPS. Null
    /// means allowed, otherwise the reason it isn't.
    /// </summary>
    internal static string? AiRefusal(Uri uri, bool aiOn, bool networkOn)
    {
        if (!aiOn) return Lang.T("AI chat is turned off in Settings.");
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return Lang.T("Only http and https addresses work.");
        if (IsLoopback(uri)) return null;
        if (!networkOn) return Lang.T("Network access is off (Settings › Privacy & network). Only a model on this PC works without it.");
        if (uri.Scheme != Uri.UriSchemeHttps) return Lang.T("Online services must use https.");
        return null;
    }

    internal static bool IsLoopback(Uri uri) => uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
        (uri.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6 && uri.IsLoopback);

    /// <summary>
    /// Sends one AI chat request (a model list or a conversation) after the checks in <see cref="AiRefusal"/>. Returns as
    /// soon as the reply's headers arrive, so the answer can be read as it streams. The ledger records the host and
    /// purpose, never what was asked or answered. No cookies, no redirects.
    /// </summary>
    public async Task<HttpResponseMessage> SendAiAsync(HttpRequestMessage request, string purpose, CancellationToken ct)
    {
        var uri = request.RequestUri ?? throw new InvalidOperationException("No address.");
        if (AiRefusal(uri, _ai(), Allowed) is { } why)
        {
            Record(uri.Host, purpose, "BLOCKED (" + why.TrimEnd('.') + ")");
            throw new InvalidOperationException(why);
        }
        foreach (var h in request.Headers)
            if (!AiHeaders.Contains(h.Key, StringComparer.OrdinalIgnoreCase)) throw new InvalidOperationException("Header not allowed: " + h.Key);
        static HttpClient Client(bool proxy) => new(new SocketsHttpHandler
        {
            UseCookies = false, AllowAutoRedirect = false, UseProxy = proxy, ConnectTimeout = TimeSpan.FromSeconds(10)
        }) { Timeout = Timeout.InfiniteTimeSpan };
        var client = IsLoopback(uri) ? (_localAiClient ??= Client(false)) : (_aiClient ??= Client(true));
        // Waiting for the first byte: a local model may need a while to load; an online one shouldn't.
        using var first = CancellationTokenSource.CreateLinkedTokenSource(ct);
        first.CancelAfter(TimeSpan.FromSeconds(IsLoopback(uri) ? 180 : 60));
        var host = IsLoopback(uri) ? Lang.F($"{uri.Host} (this PC)") : uri.Host;
        try
        {
            var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, first.Token);
            Record(host, purpose, response.IsSuccessStatusCode ? "OK" : "FAILED: HTTP " + (int)response.StatusCode);
            return response;
        }
        catch (Exception ex)
        {
            Record(host, purpose, ct.IsCancellationRequested ? "STOPPED" : "FAILED: " + ex.GetType().Name);
            throw;
        }
    }

    internal NetworkGate(Func<PrivacySettings> privacy, HttpClient client) : this(privacy) => _client = client;

    private int _generation;

    internal void Revoke()
    {
        ++_generation;
        _client?.CancelPendingRequests();
    }

    public bool Allowed => _privacy().NetworkAllowed;
    public IReadOnlyList<Entry> Ledger { get { lock (_ledger) return _ledger.ToArray(); } }
    public int RequestCount { get { lock (_ledger) return _ledger.Count; } }

    public async Task<string> GetStringAsync(string url, string purpose, CancellationToken token = default)
    {
        var uri = new Uri(url);
        if (!Allowed)
        {
            Record(uri.Host, purpose, "BLOCKED (network is off)");
            throw new InvalidOperationException("Network access is turned off in Settings › Privacy.");
        }
        if (uri.Scheme != Uri.UriSchemeHttps) throw new InvalidOperationException("Only HTTPS requests are permitted.");
        _client ??= new HttpClient(new SocketsHttpHandler { UseCookies = false, AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = 8 << 20 };
        var generation = _generation;
        try
        {
            var text = await _client.GetStringAsync(uri, token);
            if (!Allowed || generation != _generation) throw new OperationCanceledException();
            token.ThrowIfCancellationRequested();
            Record(uri.Host, purpose, "OK");
            return text;
        }
        catch (OperationCanceledException) when (!Allowed || token.IsCancellationRequested || generation != _generation)
        {
            Record(uri.Host, purpose, "CANCELLED");
            throw;
        }
        catch (Exception ex)
        {
            Record(uri.Host, purpose, "FAILED: " + ex.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Something Windows fetches for WinOrbit (the Microsoft Store version's update check, through Windows' Store
    /// service). WinOrbit opens no connection itself, but the same rules apply: refused while the switch is off, and
    /// recorded in the ledger under <paramref name="service"/>.
    /// </summary>
    public async Task<T> ThroughWindowsAsync<T>(string service, string purpose, Func<Task<T>> call)
    {
        if (!Allowed)
        {
            Record(service, purpose, "BLOCKED (network is off)");
            throw new InvalidOperationException("Network access is turned off in Settings › Privacy.");
        }
        try
        {
            var result = await call();
            Record(service, purpose, "OK");
            return result;
        }
        catch (Exception ex)
        {
            Record(service, purpose, "FAILED: " + ex.GetType().Name);
            throw;
        }
    }

    private void Record(string host, string purpose, string result)
    {
        lock (_ledger)
        {
            _ledger.Add(new Entry(DateTime.Now, host, purpose, result));
            if (_ledger.Count > 200) _ledger.RemoveAt(0);
        }
    }
}

public sealed record WeatherPlace(string Name, string Region, double Lat, double Lon)
{
    public override string ToString() => string.IsNullOrEmpty(Region) ? Name : $"{Name}, {Region}";
}

public sealed record WeatherDay(DateTime Date, double Min, double Max, int Code, int RainChance = -1, DateTime? Sunrise = null, DateTime? Sunset = null);

/// <summary>One hour of the forecast, in the place's own local time.</summary>
public sealed record WeatherHour(DateTime Time, double Temperature, int Code, bool IsDay, int RainChance);

public sealed class WeatherReport
{
    public double Temperature, Feels, Wind;
    public int Code;
    public int Humidity = -1;
    public bool IsDay = true;
    public List<WeatherDay> Days = new();
    public List<WeatherHour> Hours = new();
    public DateTime Fetched = DateTime.Now;
}

/// <summary>
/// Optional weather through Open-Meteo (no account, no API key). Off by default.
/// The only data sent is the coordinates of the place the user typed in.
/// </summary>
public sealed class WeatherService
{
    private readonly NetworkGate _net;
    private readonly Func<PrivacySettings> _privacy;
    private WeatherReport? _cache;
    private CancellationTokenSource _session = new();
    private Task<WeatherReport?>? _pending;
    internal event Action? Invalidated;

    public WeatherService(NetworkGate net, Func<PrivacySettings> privacy) { _net = net; _privacy = privacy; }

    public bool Enabled => _privacy().NetworkAllowed && _privacy().WeatherEnabled && !string.IsNullOrEmpty(_privacy().WeatherPlace);

    public async Task<List<WeatherPlace>> SearchAsync(string query, CancellationToken token = default)
    {
        using var search = CancellationTokenSource.CreateLinkedTokenSource(token, _session.Token);
        var url = "https://geocoding-api.open-meteo.com/v1/search?count=6&format=json&name=" + Uri.EscapeDataString(query);
        using var doc = JsonDocument.Parse(await _net.GetStringAsync(url, "Weather: find place", search.Token));
        search.Token.ThrowIfCancellationRequested();
        var list = new List<WeatherPlace>();
        if (doc.RootElement.TryGetProperty("results", out var results))
            foreach (var r in results.EnumerateArray())
            {
                var region = string.Join(", ", new[] { Str(r, "admin1"), Str(r, "country") }.Where(s => s.Length > 0));
                list.Add(new WeatherPlace(Str(r, "name"), region, r.GetProperty("latitude").GetDouble(), r.GetProperty("longitude").GetDouble()));
            }
        return list;
    }

    private static string Str(JsonElement e, string name) => e.Text(name) ?? "";

    /// <summary>Current conditions; cached for 30 minutes so a visible widget makes at most two requests an hour.</summary>
    public Task<WeatherReport?> GetAsync(bool force = false)
    {
        if (!Enabled) return Task.FromResult<WeatherReport?>(null);
        if (_pending is { IsCompleted: false }) return _pending;
        if (!force && _cache is not null && DateTime.Now - _cache.Fetched < TimeSpan.FromMinutes(30))
            return Task.FromResult<WeatherReport?>(_cache);
        return _pending = FetchAsync(_session.Token);
    }

    private async Task<WeatherReport?> FetchAsync(CancellationToken token)
    {
        var p = _privacy();
        var ci = CultureInfo.InvariantCulture;
        var url = $"https://api.open-meteo.com/v1/forecast?latitude={p.WeatherLat.ToString("0.###", ci)}&longitude={p.WeatherLon.ToString("0.###", ci)}" +
                  "&current=temperature_2m,apparent_temperature,weather_code,wind_speed_10m,is_day,relative_humidity_2m" +
                  "&hourly=temperature_2m,weather_code,is_day,precipitation_probability&forecast_hours=25" +
                  "&daily=weather_code,temperature_2m_max,temperature_2m_min,sunrise,sunset,precipitation_probability_max&timezone=auto&forecast_days=7" +
                  (p.WeatherFahrenheit ? "&temperature_unit=fahrenheit&wind_speed_unit=mph" : "");
        try
        {
            var json = await _net.GetStringAsync(url, "Weather: forecast", token);
            if (token.IsCancellationRequested || !Enabled) return null;
            using var doc = JsonDocument.Parse(json);
            return _cache = Parse(doc.RootElement);
        }
        catch (Exception) when (token.IsCancellationRequested) { return null; }
    }

    public void Invalidate()
    {
        var previous = _session;
        _session = new();
        _cache = null;
        _pending = null;
        previous.Cancel();
        previous.Dispose();
        Invalidated?.Invoke();
    }

    /// <summary>The last report fetched, without asking the network (for the launcher's tile and the island).</summary>
    public WeatherReport? Last => Enabled ? _cache : null;

    /// <summary>A temperature just under zero would be written "-0°". NaN, a gap, stays NaN.</summary>
    private static double NoMinusZero(double v) => v > -0.5 && v <= 0 ? 0 : v;

    internal static WeatherReport Parse(JsonElement root)
    {
        var cur = root.GetProperty("current");
        var report = new WeatherReport
        {
            Temperature = NoMinusZero(cur.GetProperty("temperature_2m").GetDouble()),
            Feels = NoMinusZero(cur.GetProperty("apparent_temperature").GetDouble()),
            Wind = cur.GetProperty("wind_speed_10m").GetDouble(),
            Code = cur.GetProperty("weather_code").GetInt32(),
            Humidity = cur.TryGetProperty("relative_humidity_2m", out var h) && h.ValueKind == JsonValueKind.Number ? (int)Math.Round(h.GetDouble()) : -1,
            IsDay = !cur.TryGetProperty("is_day", out var d) || d.ValueKind != JsonValueKind.Number || d.GetInt32() == 1,
        };
        if (root.TryGetProperty("daily", out var daily))
        {
            var dates = Dates(daily, "time");
            var max = Numbers(daily, "temperature_2m_max");
            var min = Numbers(daily, "temperature_2m_min");
            var code = Numbers(daily, "weather_code");
            var rain = Numbers(daily, "precipitation_probability_max");
            var rise = Dates(daily, "sunrise");
            var set = Dates(daily, "sunset");
            for (var i = 0; i < dates.Length && i < min.Length && i < max.Length && i < code.Length; i++)
                report.Days.Add(new WeatherDay(dates[i], NoMinusZero(min[i]), NoMinusZero(max[i]), (int)code[i], i < rain.Length ? (int)rain[i] : -1,
                    i < rise.Length ? rise[i] : null, i < set.Length ? set[i] : null));
        }
        if (root.TryGetProperty("hourly", out var hourly))
        {
            var times = Dates(hourly, "time");
            var temp = Numbers(hourly, "temperature_2m", double.NaN);   // a gap in the line, not a fall to 0°
            var code = Numbers(hourly, "weather_code");
            var day = Numbers(hourly, "is_day");
            var rain = Numbers(hourly, "precipitation_probability");
            for (var i = 0; i < times.Length && i < temp.Length && i < code.Length; i++)
                report.Hours.Add(new WeatherHour(times[i], NoMinusZero(temp[i]), (int)code[i], i >= day.Length || day[i] >= 1, i < rain.Length ? (int)rain[i] : -1));
        }
        return report;
    }

    // Missing or null values (Open-Meteo sends null for hours it has no model data for) read as 0 rather than failing.
    private static double[] Numbers(JsonElement e, string name, double missing = 0) =>
        e.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.Array
            ? a.EnumerateArray().Select(v => v.ValueKind == JsonValueKind.Number ? v.GetDouble() : missing).ToArray()
            : Array.Empty<double>();

    private static DateTime[] Dates(JsonElement e, string name) =>
        e.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.Array
            ? a.EnumerateArray().Select(v => v.ValueKind == JsonValueKind.String && DateTime.TryParse(v.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : DateTime.MinValue).ToArray()
            : Array.Empty<DateTime>();

    /// <summary>WMO weather code → (description, line icon path from <see cref="Design.LineIcons"/>); clear nights show the moon.</summary>
    public static (string Text, string Icon) Describe(int code, bool isDay) =>
        !isDay && code is 0 or 1 ? (code == 0 ? Lang.T("Clear|sky") : Lang.T("Mostly clear"), Design.LineIcons.Moon) : Describe(code);

    /// <summary>WMO weather code → (description, line icon path from <see cref="Design.LineIcons"/>).</summary>
    public static (string Text, string Icon) Describe(int code) => code switch
    {
        0 => (Lang.T("Clear|sky"), Design.LineIcons.Sun),
        1 or 2 => (Lang.T("Partly cloudy"), Design.LineIcons.CloudSun),
        3 => (Lang.T("Overcast"), Design.LineIcons.Cloud),
        45 or 48 => (Lang.T("Fog"), Design.LineIcons.Fog),
        >= 51 and <= 57 => (Lang.T("Drizzle"), Design.LineIcons.Rain),
        >= 61 and <= 67 => (Lang.T("Rain"), Design.LineIcons.Rain),
        >= 71 and <= 77 => (Lang.T("Snow"), Design.LineIcons.Snow),
        >= 80 and <= 82 => (Lang.T("Showers"), Design.LineIcons.Rain),
        85 or 86 => (Lang.T("Snow showers"), Design.LineIcons.Snow),
        >= 95 => (Lang.T("Thunderstorm"), Design.LineIcons.Storm),
        _ => (Lang.T("Unknown"), Design.LineIcons.Cloud)
    };
}
