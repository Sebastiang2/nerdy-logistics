using Dapper;
using MySqlConnector;
using NerdyLogistics.BuildingBlocks.Contracts;
using NerdyLogistics.BuildingBlocks.Messaging;

namespace NerdyLogistics.Shipment;

/// <summary>Creates one consignment per confirmed booking. The consignment number is what the customer tracks.</summary>
public sealed class ProcessShipment(ILogger<ProcessShipment> logger) : IEventHandler<BookingConfirmed>
{
    public async Task HandleAsync(EventEnvelope<BookingConfirmed> message, MySqlTransaction transaction, CancellationToken ct)
    {
        var booking = message.Payload;
        var connection = transaction.Connection!;
        var consignmentNumber = $"NL{Random.Shared.NextInt64(1_000_000_000_000):D12}";
        await connection.ExecuteAsync(
            """
            INSERT INTO shipments (consignment_number, booking_id, correlation_id, booking_type,
                                   sender_postcode, recipient_postcode, weight_kg, status)
            VALUES (@consignmentNumber, @BookingId, @CorrelationId, @BookingType,
                    @SenderPostcode, @RecipientPostcode, @WeightKg, 'Processed')
            ON DUPLICATE KEY UPDATE booking_id = booking_id
            """,
            new
            {
                consignmentNumber,
                booking.BookingId,
                message.CorrelationId,
                booking.BookingType,
                booking.SenderPostcode,
                booking.RecipientPostcode,
                booking.WeightKg,
            },
            transaction);

        var stored = await connection.ExecuteScalarAsync<string?>(
            "SELECT consignment_number FROM shipments WHERE booking_id = @BookingId", booking, transaction);
        // Nothing stored means the random number belonged to another parcel. Failing sends the event round
        // the retry queue, and the next attempt draws a new number.
        if (stored is null) throw new InvalidOperationException("Consignment number already in use");
        if (stored != consignmentNumber)
        {
            logger.LogWarning("{BookingId} already has consignment {ConsignmentNumber}, ignoring", booking.BookingId, stored);
            return;
        }

        await Outbox.EnqueueAsync(transaction, message.CorrelationId,
            new ShipmentProcessed(consignmentNumber, booking.BookingId, booking.PaymentReference, booking.BookingType));
    }
}
