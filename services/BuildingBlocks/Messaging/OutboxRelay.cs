using System.Data;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Text;
using Dapper;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MySqlConnector;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace NerdyLogistics.BuildingBlocks.Messaging;

/// <summary>
/// Publishes stored events and marks them published only after the broker confirms.
/// A crash in between publishes the event again, which consumers must tolerate.
/// Published rows are kept, because recovery in the standby cloud replays them.
/// </summary>
public sealed class OutboxRelay(
    RabbitConnection rabbit,
    MySqlDataSource dataSource,
    IOptions<MessagingOptions> options,
    ServiceInfo service,
    ILogger<OutboxRelay> logger) : BackgroundService
{
    private const int BatchSize = 50;
    private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(1);

    private sealed record OutboxRow(long Id, Guid EventId, string EventType, string CorrelationId, string? TraceParent, string Body);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["Service"] = service.Name });
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var channel = await rabbit.CreateChannelAsync(stoppingToken);
                await Topology.DeclareExchangeAsync(channel, stoppingToken);
                while (channel.IsOpen)
                {
                    if (await PublishBatchAsync(channel, stoppingToken) < BatchSize)
                        await Task.Delay(options.Value.OutboxPollMs, stoppingToken);
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Outbox relay interrupted, retrying: {Error}", ex.Message);
                await Task.Delay(ReconnectDelay, stoppingToken);
            }
        }
    }

    private async Task<int> PublishBatchAsync(IChannel channel, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        // Read committed avoids gap locks, which would block new outbox rows while this batch is published.
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        // SKIP LOCKED lets several replicas relay at once without sending the same row twice.
        var rows = (await connection.QueryAsync<OutboxRow>(
            """
            SELECT id AS Id, event_id AS EventId, event_type AS EventType, correlation_id AS CorrelationId,
                   trace_parent AS TraceParent, body AS Body
            FROM outbox
            WHERE published_at IS NULL AND next_attempt_at <= UTC_TIMESTAMP(6)
            ORDER BY id LIMIT @BatchSize
            FOR UPDATE SKIP LOCKED
            """,
            new { BatchSize }, transaction)).AsList();
        if (rows.Count == 0) return 0;

        var published = new List<long>();
        ExceptionDispatchInfo? interrupted = null;
        foreach (var row in rows)
        {
            try
            {
                await PublishAsync(channel, row, ct);
                published.Add(row.Id);
            }
            catch (PublishException ex)
            {
                var reason = ex.IsReturn ? "unroutable" : "rejected by broker";
                logger.LogError("Event {EventId} {EventType} not published: {Reason}. CorrelationId {CorrelationId}",
                    row.EventId, row.EventType, reason, row.CorrelationId);
                await connection.ExecuteAsync(
                    """
                    UPDATE outbox
                    SET next_attempt_at = UTC_TIMESTAMP(6) + INTERVAL LEAST(POW(2, LEAST(attempts, 6)), 60) SECOND,
                        attempts = attempts + 1, last_error = @reason
                    WHERE id = @Id
                    """,
                    new { row.Id, reason }, transaction);
            }
            catch (Exception ex)
            {
                // Connection lost or shutting down. Save what was confirmed, then let the caller reconnect.
                interrupted = ExceptionDispatchInfo.Capture(ex);
                break;
            }
        }

        if (published.Count > 0)
            await connection.ExecuteAsync(
                "UPDATE outbox SET published_at = UTC_TIMESTAMP(6), attempts = attempts + 1, last_error = NULL WHERE id IN @published",
                new { published }, transaction);
        await transaction.CommitAsync(CancellationToken.None);
        interrupted?.Throw();
        return rows.Count;
    }

    private async Task PublishAsync(IChannel channel, OutboxRow row, CancellationToken ct)
    {
        using var activity = Telemetry.Start($"publish {row.EventType}", ActivityKind.Producer, row.TraceParent);
        activity?.SetTag("messaging.system", "rabbitmq");
        activity?.SetTag("messaging.message.id", row.EventId.ToString());
        activity?.SetTag("messaging.message.conversation_id", row.CorrelationId);

        var properties = new BasicProperties
        {
            ContentType = "application/json",
            DeliveryMode = DeliveryModes.Persistent,
            MessageId = row.EventId.ToString(),
            CorrelationId = row.CorrelationId,
            Type = row.EventType,
            Headers = new Dictionary<string, object?> { [Telemetry.TraceParentHeader] = activity?.Id ?? row.TraceParent },
        };
        // mandatory: the broker returns the message instead of silently dropping it when no queue is bound.
        await channel.BasicPublishAsync(Topology.Exchange, row.EventType, mandatory: true, properties, Encoding.UTF8.GetBytes(row.Body), ct);
        logger.LogInformation("Published {EventType} {EventId}. CorrelationId {CorrelationId}", row.EventType, row.EventId, row.CorrelationId);
    }
}
