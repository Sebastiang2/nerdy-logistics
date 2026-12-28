using Dapper;
using MySqlConnector;
using NerdyLogistics.BuildingBlocks;
using NerdyLogistics.BuildingBlocks.Contracts;
using NerdyLogistics.Tracking;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults("tracking");
builder.AddEventConsumer<ShipmentProcessed, StartTracking>("tracking.shipment");
var app = builder.Build();

app.MapGet("/tracking/{consignmentNumber}", async (string consignmentNumber, MySqlDataSource db, CancellationToken ct) =>
{
    await using var connection = await db.OpenConnectionAsync(ct);
    var tracking = await connection.QuerySingleOrDefaultAsync<TrackingRow>(
        """
        SELECT consignment_number AS ConsignmentNumber, booking_id AS BookingId, booking_type AS BookingType,
               correlation_id AS CorrelationId, status AS Status
        FROM tracking WHERE consignment_number = @consignmentNumber
        """,
        new { consignmentNumber });
    if (tracking is null) return Results.NotFound();

    var history = await connection.QueryAsync<HistoryEntry>(
        """
        SELECT status AS Status, occurred_at AS OccurredAt FROM tracking_history
        WHERE consignment_number = @consignmentNumber ORDER BY occurred_at, id
        """,
        new { consignmentNumber });
    return Results.Ok(new
    {
        tracking.ConsignmentNumber, tracking.BookingId, tracking.BookingType, tracking.CorrelationId, tracking.Status, History = history,
    });
});

await app.RunServiceAsync(typeof(StartTracking).Assembly);

namespace NerdyLogistics.Tracking
{
    public sealed record TrackingRow(string ConsignmentNumber, string BookingId, string BookingType, string CorrelationId, string Status);
    public sealed record HistoryEntry(string Status, DateTime OccurredAt);
}
