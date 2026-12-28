using Dapper;
using MySqlConnector;
using NerdyLogistics.BuildingBlocks.Contracts;
using NerdyLogistics.BuildingBlocks.Messaging;

namespace NerdyLogistics.Tracking;

/// <summary>
/// Starts tracking a consignment once it is processed. TrackingStarted is kept as history only:
/// nothing consumes it yet, and publishing it would be unroutable (docs/17, D-06).
/// </summary>
public sealed class StartTracking(ILogger<StartTracking> logger) : IEventHandler<ShipmentProcessed>
{
    public async Task HandleAsync(EventEnvelope<ShipmentProcessed> message, MySqlTransaction transaction, CancellationToken ct)
    {
        var shipment = message.Payload;
        var connection = transaction.Connection!;
        var isNew = await connection.ExecuteAsync(
            """
            INSERT IGNORE INTO tracking (consignment_number, booking_id, booking_type, correlation_id, status)
            VALUES (@ConsignmentNumber, @BookingId, @BookingType, @CorrelationId, 'TrackingStarted')
            """,
            new { shipment.ConsignmentNumber, shipment.BookingId, shipment.BookingType, message.CorrelationId }, transaction) == 1;
        if (!isNew)
        {
            logger.LogWarning("{ConsignmentNumber} is already tracked, ignoring", shipment.ConsignmentNumber);
            return;
        }

        await connection.ExecuteAsync(
            """
            INSERT INTO tracking_history (consignment_number, status, occurred_at)
            VALUES (@ConsignmentNumber, 'ShipmentProcessed', @ProcessedAt), (@ConsignmentNumber, 'TrackingStarted', UTC_TIMESTAMP(6))
            """,
            new { shipment.ConsignmentNumber, ProcessedAt = message.OccurredAt.UtcDateTime }, transaction);
    }
}
