using Dapper;
using MySqlConnector;
using NerdyLogistics.BuildingBlocks;
using NerdyLogistics.BuildingBlocks.Contracts;
using NerdyLogistics.Shipment;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults("shipment");
builder.AddEventConsumer<BookingConfirmed, ProcessShipment>("shipment.booking");
var app = builder.Build();

const string SelectShipment =
    """
    SELECT consignment_number AS ConsignmentNumber, booking_id AS BookingId, correlation_id AS CorrelationId,
           booking_type AS BookingType, sender_postcode AS SenderPostcode, recipient_postcode AS RecipientPostcode,
           weight_kg AS WeightKg, status AS Status, created_at AS CreatedAt
    FROM shipments
    """;

app.MapGet("/shipments", async (string bookingId, MySqlDataSource db, CancellationToken ct) =>
{
    await using var connection = await db.OpenConnectionAsync(ct);
    var shipment = await connection.QuerySingleOrDefaultAsync<ShipmentView>(
        $"{SelectShipment} WHERE booking_id = @bookingId", new { bookingId });
    return shipment is null ? Results.NotFound() : Results.Ok(shipment);
});

// Several bookings in one call, for a list of parcels. Bookings without a shipment are left out.
app.MapGet("/shipments/by-bookings", async (string[] bookingId, MySqlDataSource db, CancellationToken ct) =>
{
    if (bookingId.Length is 0 or > 50) return Results.BadRequest();
    await using var connection = await db.OpenConnectionAsync(ct);
    return Results.Ok(await connection.QueryAsync<ShipmentView>($"{SelectShipment} WHERE booking_id IN @bookingId", new { bookingId }));
});

await app.RunServiceAsync(typeof(ProcessShipment).Assembly);

namespace NerdyLogistics.Shipment
{
    public sealed record ShipmentView(
        string ConsignmentNumber, string BookingId, string CorrelationId, string BookingType, string SenderPostcode,
        string RecipientPostcode, decimal WeightKg, string Status, DateTime CreatedAt);
}
