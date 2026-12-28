using Dapper;
using MySqlConnector;
using NerdyLogistics.BuildingBlocks.Contracts;
using NerdyLogistics.BuildingBlocks.Messaging;

namespace NerdyLogistics.Booking;

/// <summary>
/// Books the paid parcel, or records why it cannot be carried so that Payment refunds it.
/// One booking per payment.
/// </summary>
public sealed class BookParcel(ILogger<BookParcel> logger) : IEventHandler<PaymentCompleted>
{
    /// <summary>Heaviest parcel accepted. Synthetic business rule.</summary>
    public const decimal MaxWeightKg = 35m;

    public async Task HandleAsync(EventEnvelope<PaymentCompleted> message, MySqlTransaction transaction, CancellationToken ct)
    {
        var parcel = message.Payload;
        var connection = transaction.Connection!;
        var inArea = await connection.ExecuteScalarAsync<bool>(
            """
            SELECT EXISTS (SELECT 1 FROM delivery_areas WHERE @SenderPostcode BETWEEN first_postcode AND last_postcode)
               AND EXISTS (SELECT 1 FROM delivery_areas WHERE @RecipientPostcode BETWEEN first_postcode AND last_postcode)
            """,
            parcel, transaction);
        var failure = !inArea ? BookingFailureReasons.OutsideDeliveryArea
            : parcel.WeightKg > MaxWeightKg ? BookingFailureReasons.OverWeightLimit
            : null;
        var bookingId = $"bkg-{Guid.CreateVersion7():N}";

        // The inbox stops a repeated event. This unique key also stops a second event for the same payment.
        await connection.ExecuteAsync(
            """
            INSERT INTO bookings (booking_id, payment_reference, correlation_id, customer_reference, booking_type,
                                  sender_postcode, recipient_postcode, weight_kg, status, failure_reason)
            VALUES (@bookingId, @PaymentReference, @CorrelationId, @CustomerReference, @BookingType,
                    @SenderPostcode, @RecipientPostcode, @WeightKg, @status, @failure)
            ON DUPLICATE KEY UPDATE payment_reference = payment_reference
            """,
            new
            {
                bookingId,
                parcel.PaymentReference,
                message.CorrelationId,
                parcel.CustomerReference,
                parcel.BookingType,
                parcel.SenderPostcode,
                parcel.RecipientPostcode,
                parcel.WeightKg,
                status = failure is null ? "Confirmed" : "Failed",
                failure,
            },
            transaction);
        var storedId = await connection.ExecuteScalarAsync<string>(
            "SELECT booking_id FROM bookings WHERE payment_reference = @PaymentReference", parcel, transaction);
        if (storedId != bookingId)
        {
            logger.LogWarning("{PaymentReference} already has {BookingId}, ignoring", parcel.PaymentReference, storedId);
            return;
        }

        if (failure is null)
            await Outbox.EnqueueAsync(transaction, message.CorrelationId, new BookingConfirmed(
                bookingId, parcel.PaymentReference, parcel.BookingType, parcel.SenderPostcode, parcel.RecipientPostcode, parcel.WeightKg));
        else
            await Outbox.EnqueueAsync(transaction, message.CorrelationId, new BookingFailed(parcel.PaymentReference, failure));
    }
}
