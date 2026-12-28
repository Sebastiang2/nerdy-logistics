using Dapper;
using MySqlConnector;
using NerdyLogistics.Booking;
using NerdyLogistics.BuildingBlocks;
using NerdyLogistics.BuildingBlocks.Contracts;

const string SelectBooking =
    """
    SELECT booking_id AS BookingId, payment_reference AS PaymentReference, correlation_id AS CorrelationId,
           booking_type AS BookingType, sender_postcode AS SenderPostcode, recipient_postcode AS RecipientPostcode,
           weight_kg AS WeightKg, status AS Status, failure_reason AS FailureReason, created_at AS CreatedAt
    FROM bookings
    """;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults("booking");
builder.AddEventConsumer<PaymentCompleted, BookParcel>("booking.payment");
var app = builder.Build();

app.MapGet("/bookings/{bookingId}", (string bookingId, MySqlDataSource db, CancellationToken ct) =>
    FindAsync(db, $"{SelectBooking} WHERE booking_id = @key", bookingId, ct));

// A customer who has just paid knows the payment reference, not the booking ID.
app.MapGet("/bookings", (string paymentReference, MySqlDataSource db, CancellationToken ct) =>
    FindAsync(db, $"{SelectBooking} WHERE payment_reference = @key", paymentReference, ct));

// "My parcels" on the customer page: the customer's 20 newest bookings.
app.MapGet("/customers/{customerReference}/bookings", async (string customerReference, MySqlDataSource db, CancellationToken ct) =>
{
    await using var connection = await db.OpenConnectionAsync(ct);
    return await connection.QueryAsync<BookingView>(
        $"{SelectBooking} WHERE customer_reference = @customerReference ORDER BY created_at DESC, booking_id DESC LIMIT 20", new { customerReference });
});

await app.RunServiceAsync(typeof(BookParcel).Assembly);

static async Task<IResult> FindAsync(MySqlDataSource db, string sql, string key, CancellationToken ct)
{
    await using var connection = await db.OpenConnectionAsync(ct);
    return await connection.QuerySingleOrDefaultAsync<BookingView>(sql, new { key }) is { } booking ? Results.Ok(booking) : Results.NotFound();
}

namespace NerdyLogistics.Booking
{
    public sealed record BookingView(
        string BookingId, string PaymentReference, string CorrelationId, string BookingType, string SenderPostcode,
        string RecipientPostcode, decimal WeightKg, string Status, string? FailureReason, DateTime CreatedAt);
}
