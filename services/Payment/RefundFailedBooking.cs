using Dapper;
using MySqlConnector;
using NerdyLogistics.BuildingBlocks.Contracts;
using NerdyLogistics.BuildingBlocks.Messaging;

namespace NerdyLogistics.Payment;

/// <summary>Compensation: refunds the payment when a paid booking cannot be made. The refund is simulated too.</summary>
public sealed class RefundFailedBooking(ILogger<RefundFailedBooking> logger) : IEventHandler<BookingFailed>
{
    public async Task HandleAsync(EventEnvelope<BookingFailed> message, MySqlTransaction transaction, CancellationToken ct)
    {
        var reference = message.Payload.PaymentReference;
        var connection = transaction.Connection!;
        var status = await connection.ExecuteScalarAsync<string?>(
            "SELECT status FROM payments WHERE payment_reference = @reference FOR UPDATE", new { reference }, transaction);

        if (status == "Refunded") return;
        if (status != "Completed")
            throw new InvalidOperationException("No completed payment to refund");

        await connection.ExecuteAsync(
            "UPDATE payments SET status = 'Refunded', refund_id = @refundId, updated_at = UTC_TIMESTAMP(6) WHERE payment_reference = @reference",
            new { refundId = $"sim-refund-{reference}", reference }, transaction);
        logger.LogInformation("Refunded {PaymentReference}: {Reason}", reference, message.Payload.Reason);
    }
}
