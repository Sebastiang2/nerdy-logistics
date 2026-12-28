using System.Diagnostics;
using Dapper;
using MySqlConnector;
using NerdyLogistics.BuildingBlocks.Contracts;

namespace NerdyLogistics.BuildingBlocks.Messaging;

public static class Outbox
{
    /// <summary>Stores an event in the caller's transaction, so it exists only if the business change does.</summary>
    public static Task EnqueueAsync<T>(MySqlTransaction transaction, string correlationId, T payload) where T : IEventPayload
    {
        var envelope = new EventEnvelope<T>(
            Guid.CreateVersion7(), T.EventType, T.SchemaVersion, DateTimeOffset.UtcNow, correlationId, payload);

        return transaction.Connection!.ExecuteAsync(
            """
            INSERT INTO outbox (event_id, event_type, correlation_id, trace_parent, body)
            VALUES (@EventId, @EventType, @CorrelationId, @TraceParent, @Body)
            """,
            new
            {
                envelope.EventId,
                envelope.EventType,
                envelope.CorrelationId,
                TraceParent = Activity.Current?.Id,
                Body = EventSerializer.Serialize(envelope),
            },
            transaction);
    }
}
