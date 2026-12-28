using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using NerdyLogistics.BuildingBlocks;
using OpenTelemetry;
using OpenTelemetry.Trace;

namespace NerdyLogistics.UnitTests;

public class TracingTests
{
    [Fact]
    public async Task Calls_to_other_services_are_part_of_the_trace()
    {
        var spans = new Spans();
        var builder = WebApplication.CreateBuilder();
        builder.AddCommonDefaults("test");
        builder.Services.ConfigureOpenTelemetryTracerProvider(t => t.AddProcessor(spans));
        await using var app = builder.Build();
        app.Services.GetRequiredService<TracerProvider>();

        using var client = new HttpClient();
        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync("http://127.0.0.1:1/payments")); // nothing listens there

        Assert.Contains(spans.Ended, s => s.Kind == ActivityKind.Client && s.Status == ActivityStatusCode.Error);
    }

    private sealed class Spans : BaseProcessor<Activity>
    {
        public ConcurrentBag<Activity> Ended { get; } = [];
        public override void OnEnd(Activity span) => Ended.Add(span);
    }
}
