using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NerdyLogistics.BuildingBlocks;
using NerdyLogistics.Tests;
using OpenTelemetry.Metrics;

namespace NerdyLogistics.UnitTests;

/// <summary>The numbers behind the availability and latency SLOs (docs/17, D-35).</summary>
public class HttpMetricsTests
{
    [Fact]
    public async Task Answered_requests_are_counted_by_route_and_status_and_against_the_200_ms_target()
    {
        var metrics = new Metrics();
        await using var app = Build(metrics);
        app.MapGet("/parcels/{id}", (string id) => id == "broken" ? Results.StatusCode(500) : Results.Ok());
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync();

        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        foreach (var id in new[] { "1", "2", "broken" }) await client.GetAsync($"/parcels/{id}");
        await app.StopAsync(); // the server records a request just after answering it

        var requests = metrics.Read("http.server.request.duration").Where(s => s.Tags.GetValueOrDefault("http.route") == "/parcels/{id}").ToList();
        Assert.Equal(2, requests.Single(s => s.Tags["http.response.status_code"] == "200").Count);
        Assert.Equal(1, requests.Single(s => s.Tags["http.response.status_code"] == "500").Count);
        Assert.All(requests, s => Assert.Contains(0.2, s.Buckets.Keys));
    }

    [Fact]
    public async Task Health_checks_are_not_counted_as_requests()
    {
        var metrics = new Metrics();
        await using var app = Build(metrics);
        app.MapHealth();
        app.MapGet("/parcels", () => Results.Ok());
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync();

        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        Assert.Equal(200, (int)(await client.GetAsync("/health/live")).StatusCode);
        Assert.Equal(503, (int)(await client.GetAsync("/health/ready")).StatusCode); // there is no database here
        await client.GetAsync("/parcels");
        await app.StopAsync();

        var routes = metrics.Read("http.server.request.duration").Select(s => s.Tags.GetValueOrDefault("http.route"));
        Assert.Equal(["/parcels"], routes);
    }

    [Fact]
    public async Task A_call_to_a_service_that_is_down_is_counted_by_the_caller()
    {
        var metrics = new Metrics();
        await using var app = Build(metrics);

        using var client = new HttpClient();
        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync("http://127.0.0.1:1/bookings")); // nothing listens there

        var call = Assert.Single(metrics.Read("http.client.request.duration"), s => s.Tags["server.port"] == "1");
        Assert.Equal((1, "127.0.0.1", "connection_error"), (call.Count, call.Tags["server.address"], call.Tags["error.type"]));
        Assert.Contains(0.2, call.Buckets.Keys);
    }

    private static WebApplication Build(Metrics metrics)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration["ConnectionStrings:Database"] = "Server=127.0.0.1;Port=1;Database=none";
        builder.AddCommonDefaults("test");
        builder.Services.ConfigureOpenTelemetryMeterProvider(metrics.AddTo);
        var app = builder.Build();
        app.Services.GetRequiredService<MeterProvider>();
        return app;
    }
}
