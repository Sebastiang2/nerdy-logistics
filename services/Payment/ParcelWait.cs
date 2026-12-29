using System.Diagnostics.Metrics;
using Dapper;
using MySqlConnector;
using NerdyLogistics.BuildingBlocks;
using NerdyLogistics.BuildingBlocks.Contracts;
using NerdyLogistics.BuildingBlocks.Messaging;

namespace NerdyLogistics.Payment;

/// <summary>
/// How long paid parcels wait for their consignment number, which is the Shipment SLO (docs/17, D-35).
/// nerdy.parcel.wait holds the finished waits. A parcel that is stuck never gets there, so
/// nerdy.parcel.oldest_wait shows how long the oldest one has waited so far, and 0 when none is waiting.
/// </summary>
public sealed class ParcelWait
{
    private readonly Histogram<double> _finished;
    private double _oldest = double.NaN; // NaN: not known

    public ParcelWait(IMeterFactory meters)
    {
        var meter = meters.Create(ServiceDefaults.MeterName);
        _finished = meter.CreateHistogram("nerdy.parcel.wait", "s", "Time from payment to consignment number",
            advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = [0.5, 1, 2.5, 5, 10, 30, 60, 120, 300, 600, 1800, 3600] });
        meter.CreateObservableGauge("nerdy.parcel.oldest_wait", Oldest, "s", "Wait so far of the oldest paid parcel without a consignment number");
    }

    public void Finished(TimeSpan wait) => _finished.Record(Math.Max(0, wait.TotalSeconds)); // two clocks can disagree slightly

    /// <summary>Null when it is not known. Nothing is then reported, instead of an old number that looks fresh.</summary>
    public void SetOldest(double? seconds) => Volatile.Write(ref _oldest, seconds ?? double.NaN);

    private IEnumerable<Measurement<double>> Oldest()
    {
        var seconds = Volatile.Read(ref _oldest);
        return double.IsNaN(seconds) ? [] : [new(seconds)];
    }
}

/// <summary>Notes that a paid parcel got its number, and how long it took.</summary>
public sealed class RecordConsignment(ParcelWait wait) : IEventHandler<ShipmentProcessed>
{
    private sealed record Row(DateTime CreatedAt, DateTime? NumberedAt);

    public async Task HandleAsync(EventEnvelope<ShipmentProcessed> message, MySqlTransaction transaction, CancellationToken ct)
    {
        var connection = transaction.Connection!;
        var reference = message.Payload.PaymentReference;
        var payment = await connection.QuerySingleOrDefaultAsync<Row>(
            "SELECT created_at AS CreatedAt, numbered_at AS NumberedAt FROM payments WHERE payment_reference = @reference FOR UPDATE",
            new { reference }, transaction) ?? throw new InvalidOperationException("No payment for this shipment");
        if (payment.NumberedAt is not null) return;

        var numberedAt = message.OccurredAt.UtcDateTime;
        await connection.ExecuteAsync(
            "UPDATE payments SET numbered_at = @numberedAt WHERE payment_reference = @reference", new { numberedAt, reference }, transaction);
        // Counted just before the commit. If the commit fails, the retry counts the parcel again, which is rare and harmless.
        wait.Finished(numberedAt - payment.CreatedAt);
    }
}

/// <summary>Looks up the oldest waiting parcel at a steady pace. Every replica reports the same number.</summary>
public sealed class OldestWaitPoller(ParcelWait wait, MySqlDataSource dataSource, IConfiguration configuration, ILogger<OldestWaitPoller> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(configuration.GetValue("Metrics:OldestWaitPollMs", 10_000)));
        do
        {
            try
            {
                await using var connection = await dataSource.OpenConnectionAsync(stoppingToken);
                wait.SetOldest(await connection.ExecuteScalarAsync<double>(new CommandDefinition(
                    """
                    SELECT COALESCE(TIMESTAMPDIFF(MICROSECOND, MIN(created_at), UTC_TIMESTAMP(6)) / 1e6, 0)
                    FROM payments WHERE status = 'Completed' AND numbered_at IS NULL
                    """, cancellationToken: stoppingToken)));
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                wait.SetOldest(null);
                logger.LogWarning("Could not look up the oldest waiting parcel: {Error}", ex.Message);
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
