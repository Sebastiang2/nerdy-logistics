using System.Data;
using System.Text.RegularExpressions;
using Dapper;
using MySqlConnector;
using NerdyLogistics.BuildingBlocks.Contracts;
using NerdyLogistics.BuildingBlocks.Messaging;

namespace NerdyLogistics.Payment;

/// <summary>
/// A customer pays for one parcel booking. The payment is simulated: no provider is called and no money moves.
/// SimulatedOutcome lets a test choose between an approved and a declined payment.
/// </summary>
public sealed record PaymentRequest(
    string CustomerReference,
    string BookingType,
    string SenderPostcode,
    string RecipientPostcode,
    decimal WeightKg,
    long AmountMinor,
    string Currency,
    string SimulatedOutcome = "succeeded")
{
    public static bool IsReference(string? value) => value is not null && Regex.IsMatch(value, @"\A[A-Za-z0-9_-]{1,64}\z");
    private static bool IsPostcode(string value) => Regex.IsMatch(value, @"\A[0-9]{4}\z");

    // Only the format is checked here. Whether the parcel can be carried is Booking's decision.
    public bool IsValid() =>
        IsReference(CustomerReference) && BookingTypes.IsValid(BookingType)
        && IsPostcode(SenderPostcode) && IsPostcode(RecipientPostcode)
        && WeightKg is > 0 and <= 1000 && decimal.Round(WeightKg, 3) == WeightKg
        && AmountMinor > 0 && Regex.IsMatch(Currency, @"\A[A-Z]{3}\z")
        && SimulatedOutcome is "succeeded" or "failed";
}

/// <summary>CustomerReference lets the customer page show a receipt only to the customer who paid.</summary>
public sealed record PaymentView(string PaymentReference, string CustomerReference, string CorrelationId, string Status, string? RefundId);

public enum CreateResult { Created, Repeated, Conflict }

public sealed class PaymentService(MySqlDataSource dataSource, ILogger<PaymentService> logger)
{
    private const string Select =
        """
        SELECT payment_reference AS PaymentReference, correlation_id AS CorrelationId, customer_reference AS CustomerReference,
               booking_type AS BookingType, sender_postcode AS SenderPostcode, recipient_postcode AS RecipientPostcode,
               weight_kg AS WeightKg, amount_minor AS AmountMinor, currency AS Currency, status AS Status, refund_id AS RefundId
        FROM payments
        """;

    private sealed record PaymentRow(
        string PaymentReference, string CorrelationId, string CustomerReference, string BookingType, string SenderPostcode,
        string RecipientPostcode, decimal WeightKg, long AmountMinor, string Currency, string Status, string? RefundId)
    {
        public PaymentView ToView() => new(PaymentReference, CustomerReference, CorrelationId, Status, RefundId);

        public PaymentRequest ToRequest() => new(CustomerReference, BookingType, SenderPostcode, RecipientPostcode,
            WeightKg, AmountMinor, Currency, Status == "Failed" ? "failed" : "succeeded");
    }

    /// <summary>
    /// The same Idempotency-Key always returns the first payment, so a client that retries
    /// after a timeout cannot pay twice or start a second booking.
    /// </summary>
    public async Task<(CreateResult Result, PaymentView? Payment)> CreateAsync(PaymentRequest request, string? idempotencyKey, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        var reference = $"pay-{Guid.CreateVersion7():N}";
        var status = request.SimulatedOutcome == "succeeded" ? "Completed" : "Failed";
        // Insert or lock the existing row in one statement, so simultaneous retries take turns.
        await connection.ExecuteAsync(
            """
            INSERT INTO payments (payment_reference, idempotency_key, correlation_id, customer_reference, booking_type,
                                  sender_postcode, recipient_postcode, weight_kg, amount_minor, currency, status)
            VALUES (@reference, @idempotencyKey, @correlationId, @CustomerReference, @BookingType,
                    @SenderPostcode, @RecipientPostcode, @WeightKg, @AmountMinor, @Currency, @status)
            ON DUPLICATE KEY UPDATE idempotency_key = idempotency_key
            """,
            new
            {
                reference,
                idempotencyKey,
                correlationId = $"journey-{Guid.CreateVersion7():N}",
                request.CustomerReference,
                request.BookingType,
                request.SenderPostcode,
                request.RecipientPostcode,
                request.WeightKg,
                request.AmountMinor,
                request.Currency,
                status,
            },
            transaction);

        var payment = idempotencyKey is null
            ? await connection.QuerySingleAsync<PaymentRow>($"{Select} WHERE payment_reference = @reference", new { reference }, transaction)
            : await connection.QuerySingleAsync<PaymentRow>($"{Select} WHERE idempotency_key = @idempotencyKey FOR UPDATE", new { idempotencyKey }, transaction);

        if (payment.PaymentReference != reference)
        {
            await transaction.CommitAsync(ct);
            var same = payment.ToRequest() == request;
            if (!same) logger.LogWarning("Idempotency-Key reused for a different payment");
            return same ? (CreateResult.Repeated, payment.ToView()) : (CreateResult.Conflict, null);
        }

        if (status == "Completed")
            await Outbox.EnqueueAsync(transaction, payment.CorrelationId, new PaymentCompleted(
                reference, request.CustomerReference, request.BookingType, request.SenderPostcode, request.RecipientPostcode, request.WeightKg));
        await transaction.CommitAsync(ct);

        logger.LogInformation("Simulated payment {PaymentReference} {Status}. CorrelationId {CorrelationId}", reference, status, payment.CorrelationId);
        return (CreateResult.Created, payment.ToView());
    }

    public async Task<PaymentView?> FindAsync(string paymentReference, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        var payment = await connection.QuerySingleOrDefaultAsync<PaymentRow>(
            $"{Select} WHERE payment_reference = @paymentReference", new { paymentReference });
        return payment?.ToView();
    }
}
