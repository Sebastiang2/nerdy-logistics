using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using MySqlConnector;
using NerdyLogistics.BuildingBlocks.Contracts;
using NerdyLogistics.BuildingBlocks.Data;
using NerdyLogistics.BuildingBlocks.Messaging;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace NerdyLogistics.BuildingBlocks;

public static class ServiceDefaults
{
    /// <summary>The meter for the platform's own measurements.</summary>
    public const string MeterName = "NerdyLogistics";

    // 0.2 is the latency target for Booking and Tracking (D-35), so the share below it can be read exactly.
    private static readonly ExplicitBucketHistogramConfiguration RequestDuration =
        new() { Boundaries = [0.005, 0.01, 0.025, 0.05, 0.1, 0.2, 0.3, 0.5, 1, 2.5, 5, 10] };

    /// <summary>Registers what the four event-driven services share: the common defaults, the broker and the outbox relay.</summary>
    public static WebApplicationBuilder AddServiceDefaults(this WebApplicationBuilder builder, string serviceName)
    {
        builder.AddCommonDefaults(serviceName);
        builder.Services.AddOptions<MessagingOptions>().BindConfiguration("Messaging").ValidateDataAnnotations().ValidateOnStart();
        builder.Services.AddSingleton<RabbitConnection>();
        builder.Services.AddHostedService<OutboxRelay>();
        return builder;
    }

    /// <summary>Registers what every workload shares, the customer page included: logging, tracing, metrics, database and health.</summary>
    public static WebApplicationBuilder AddCommonDefaults(this WebApplicationBuilder builder, string serviceName)
    {
        builder.Logging.ClearProviders().AddJsonConsole(o =>
        {
            o.IncludeScopes = true;
            o.UseUtcTimestamp = true;
            o.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
        });
        builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);

        var services = builder.Services;
        services.AddSingleton(new ServiceInfo(serviceName));
        services.ConfigureHttpJsonOptions(o =>
        {
            o.SerializerOptions.RespectNullableAnnotations = true;
            o.SerializerOptions.RespectRequiredConstructorParameters = true;
        });
        services.AddSingleton(TimeProvider.System);
        builder.Configuration.AddSecretFiles();
        services.AddSingleton(sp => new MySqlDataSource(ConnectionSettings.Database(sp.GetRequiredService<IConfiguration>())));
        // Readiness ignores the broker on purpose: reads and webhooks keep working while it is down.
        services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");

        var telemetry = services.AddOpenTelemetry()
            .ConfigureResource(r => r.AddService(serviceName, "nerdy-logistics"))
            .WithTracing(t => t
                .AddSource(Telemetry.SourceName)
                .AddSource("System.Net.Http") // calls to other services, traced by .NET itself
                .AddAspNetCoreInstrumentation(o => o.Filter = c => !c.Request.Path.StartsWithSegments("/health")))
            // .NET measures requests itself: those a service answers, and those it sends. The caller also sees
            // the calls that never got an answer, which a service that is down cannot count.
            .WithMetrics(m => m
                .AddMeter(MeterName, "Microsoft.AspNetCore.Hosting", "System.Net.Http")
                .AddView(i => i.Name is "http.server.request.duration" or "http.client.request.duration" ? RequestDuration
                    : i.Meter.Name == MeterName ? null
                    : MetricStreamConfiguration.Drop));
        if (!string.IsNullOrEmpty(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"])) telemetry.UseOtlpExporter();
        return builder;
    }

    public static WebApplicationBuilder AddEventConsumer<TEvent, THandler>(this WebApplicationBuilder builder, string queue)
        where TEvent : IEventPayload
        where THandler : class, IEventHandler<TEvent>
    {
        builder.Services.AddSingleton(new Subscription<TEvent>(queue));
        builder.Services.AddSingleton<IEventHandler<TEvent>, THandler>();
        builder.Services.AddHostedService<EventConsumer<TEvent>>();
        return builder;
    }

    /// <summary>Runs an event-driven service, with the outbox and inbox tables in its database.</summary>
    public static Task RunServiceAsync(this WebApplication app, Assembly serviceAssembly) =>
        app.MigrateAndRunAsync(typeof(ServiceDefaults).Assembly, serviceAssembly);

    /// <summary>Kubernetes asks these every few seconds. They are left out of the request metrics, or they would hide real failures.</summary>
    public static void MapHealth(this WebApplication app)
    {
        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).DisableHttpMetrics();
        app.MapHealthChecks("/health/ready").DisableHttpMetrics();
    }

    /// <summary>Maps health endpoints, applies the migrations in the given assemblies and runs.</summary>
    public static async Task MigrateAndRunAsync(this WebApplication app, params Assembly[] migrations)
    {
        app.MapHealth();
        await Migrator.ApplyAsync(app.Services.GetRequiredService<MySqlDataSource>(), migrations);
        await app.RunAsync();
    }

    private sealed class DatabaseHealthCheck(MySqlDataSource dataSource) : IHealthCheck
    {
        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
        {
            try
            {
                await using var connection = await dataSource.OpenConnectionAsync(ct);
                return await connection.PingAsync(ct) ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy();
            }
            catch (MySqlException)
            {
                return HealthCheckResult.Unhealthy("Database is unreachable");
            }
        }
    }
}
