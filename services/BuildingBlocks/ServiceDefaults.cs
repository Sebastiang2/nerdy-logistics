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
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace NerdyLogistics.BuildingBlocks;

public static class ServiceDefaults
{
    /// <summary>Registers what all four services share: logging, tracing, database, broker, outbox relay and health.</summary>
    public static WebApplicationBuilder AddServiceDefaults(this WebApplicationBuilder builder, string serviceName)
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
        services.AddOptions<MessagingOptions>().BindConfiguration("Messaging").ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton(sp =>
        {
            var connectionString = sp.GetRequiredService<IConfiguration>().GetConnectionString("Database")
                ?? throw new InvalidOperationException("ConnectionStrings:Database is not configured");
            return new MySqlDataSource(new MySqlConnectionStringBuilder(connectionString)
            {
                DateTimeKind = MySqlDateTimeKind.Utc,
            }.ConnectionString);
        });
        services.AddSingleton<RabbitConnection>();
        services.AddHostedService<OutboxRelay>();
        // Readiness ignores the broker on purpose: reads and webhooks keep working while it is down.
        services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");

        var telemetry = services.AddOpenTelemetry()
            .ConfigureResource(r => r.AddService(serviceName, "nerdy-logistics"))
            .WithTracing(t => t
                .AddSource(Telemetry.SourceName)
                .AddAspNetCoreInstrumentation(o => o.Filter = c => !c.Request.Path.StartsWithSegments("/health")));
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

    /// <summary>Applies migrations, maps health endpoints and runs the service.</summary>
    public static async Task RunServiceAsync(this WebApplication app, Assembly serviceAssembly)
    {
        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
        app.MapHealthChecks("/health/ready");
        await Migrator.ApplyAsync(
            app.Services.GetRequiredService<MySqlDataSource>(),
            typeof(ServiceDefaults).Assembly, serviceAssembly);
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
