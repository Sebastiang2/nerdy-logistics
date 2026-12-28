using Dapper;
using MySqlConnector;
using NerdyLogistics.BuildingBlocks;
using NerdyLogistics.BuildingBlocks.Contracts;
using NerdyLogistics.Shipment;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults("shipment");
builder.AddEventConsumer<BookingConfirmed, ProcessShipment>("shipment.booking");
var app = builder.Build();

app.MapGet("/shipments", async (string bookingId, MySqlDataSource db, CancellationToken ct) =>
{
    await using var connection = await db.OpenConnectionAsync(ct);
    var shipment = await connection.QuerySingleOrDefaultAsync<ShipmentView>(
        """
        SELECT consignment_number AS ConsignmentNumber, booking_id AS BookingId, correlation_id AS CorrelationId,
               booking_type AS BookingType, sender_postcode AS SenderPostcode, recipient_postcode AS RecipientPostcode,
               weight_kg AS WeightKg, status AS Status, created_at AS CreatedAt
        FROM shipments WHERE booking_id = @bookingId
        """,
        new { bookingId });
    return shipment is null ? Results.NotFound() : Results.Ok(shipment);
});

await app.RunServiceAsync(typeof(ProcessShipment).Assembly);

namespace NerdyLogistics.Shipment
{
    public sealed record ShipmentView(
        string ConsignmentNumber, string BookingId, string CorrelationId, string BookingType, string SenderPostcode,
        string RecipientPostcode, decimal WeightKg, string Status, DateTime CreatedAt);
}
