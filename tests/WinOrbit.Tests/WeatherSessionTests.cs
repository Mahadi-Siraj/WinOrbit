using System.Net;
using System.Net.Http;
using WinOrbit.Core;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class WeatherSessionTests
{
    private sealed class Forecasts : HttpMessageHandler
    {
        internal readonly List<TaskCompletionSource<HttpResponseMessage>> Requests = [];
        internal readonly List<CancellationToken> Tokens = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Tokens.Add(cancellationToken);
            Requests.Add(new(TaskCreationOptions.RunContinuationsAsynchronously));
            return Requests[^1].Task;
        }

        public void Finish(int index, int temperature) =>
            Requests[index].SetResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($$$"""{"current":{"temperature_2m":{{{temperature}}},"apparent_temperature":14,"wind_speed_10m":2,"weather_code":0}}""")
            });
    }

    private readonly PrivacySettings _settings = new() { WeatherEnabled = true, WeatherPlace = "A", NetworkAllowed = true };

    [Fact]
    public void Just_below_zero_is_not_written_as_minus_zero()
    {
        using var doc = System.Text.Json.JsonDocument.Parse("""
            {"current":{"temperature_2m":-0.3,"apparent_temperature":-0.5,"wind_speed_10m":1,"weather_code":0},
             "daily":{"time":["2026-01-02"],"temperature_2m_min":[-0.4],"temperature_2m_max":[-1.2],"weather_code":[0]}}
            """);
        var report = WeatherService.Parse(doc.RootElement);
        Assert.Equal("0", report.Temperature.ToString("0", System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(-0.5, report.Feels);
        Assert.Equal((0.0, -1.2), (report.Days[0].Min, report.Days[0].Max));
    }

    [Fact]
    public async Task Consumers_share_a_request_and_old_city_cannot_replace_new_forecast()
    {
        var fake = new Forecasts();
        using var client = new HttpClient(fake);
        var service = new WeatherService(new NetworkGate(() => _settings, client), () => _settings);
        var first = service.GetAsync();
        Assert.Same(first, service.GetAsync());
        Assert.Same(first, service.GetAsync(true));
        _settings.WeatherPlace = "B";
        _settings.WeatherFahrenheit = true;
        service.Invalidate();
        Assert.True(fake.Tokens[0].IsCancellationRequested);
        var second = service.GetAsync();
        fake.Finish(1, 72);
        var current = await second;
        fake.Finish(0, 15);
        Assert.Null(await first);
        Assert.Equal(72, current!.Temperature);
        Assert.Same(current, service.Last);
        Assert.Same(current, await service.GetAsync());
        Assert.Equal(2, fake.Requests.Count);
    }

    [Fact]
    public async Task Disable_cancels_search_and_forecast_even_if_network_is_reenabled()
    {
        var fake = new Forecasts();
        using var client = new HttpClient(fake);
        var service = new WeatherService(new NetworkGate(() => _settings, client), () => _settings);
        var forecast = service.GetAsync();
        var search = service.SearchAsync("Example");
        _settings.NetworkAllowed = false;
        service.Invalidate();
        Assert.Null(await service.GetAsync());
        Assert.All(fake.Tokens, token => Assert.True(token.IsCancellationRequested));
        _settings.NetworkAllowed = true;
        fake.Finish(1, 0);
        fake.Finish(0, 15);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => search);
        Assert.Null(await forecast);
        Assert.Null(service.Last);
    }

    [Fact]
    public async Task Master_switch_cancels_other_gate_requests_and_records_cancellation()
    {
        var fake = new Forecasts();
        using var client = new HttpClient(fake);
        var gate = new NetworkGate(() => _settings, client);
        var old = gate.GetStringAsync("https://example.invalid/version", "test");
        _settings.NetworkAllowed = false;
        gate.Revoke();
        Assert.True(fake.Tokens[0].IsCancellationRequested);
        _settings.NetworkAllowed = true;
        fake.Finish(0, 0);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => old);
        Assert.Equal("CANCELLED", Assert.Single(gate.Ledger).Result);
        var fresh = gate.GetStringAsync("https://example.invalid/version", "test");
        fake.Finish(1, 1);
        Assert.NotEmpty(await fresh);
    }
}
