namespace NerdyLogistics.IntegrationTests;

/// <summary>The numbers behind the Shipment SLO: how long a paid parcel waits for its consignment number (docs/17, D-35 and D-38).</summary>
[Collection("platform")]
public class ParcelMetricsTests(Platform platform)
{
    private double OldestWait => platform.PaymentMetrics.Read("nerdy.parcel.oldest_wait").Single().Gauge;
    private long Finished => platform.PaymentMetrics.Read("nerdy.parcel.wait").Sum(s => s.Count);
    private double TotalWait => platform.PaymentMetrics.Read("nerdy.parcel.wait").Sum(s => s.Sum);

    [Fact]
    public async Task A_parcel_that_waits_is_seen_while_it_waits_and_counted_when_it_gets_its_number()
    {
        await Wait.UntilAsync(() => Task.FromResult(OldestWait == 0)); // parcels from earlier tests are done
        var (finished, totalWait) = (Finished, TotalWait);

        await platform.StopAsync("shipment");
        try
        {
            await platform.PayAsync();
            await Wait.UntilAsync(() => Task.FromResult(OldestWait >= 1));
            Assert.Equal(finished, Finished);
        }
        finally
        {
            await platform.StartAsync("shipment");
        }

        await Wait.UntilAsync(() => Task.FromResult(OldestWait == 0));
        Assert.Equal(finished + 1, Finished);
        Assert.InRange(TotalWait - totalWait, 1, 60);
        Assert.Contains(300, platform.PaymentMetrics.Read("nerdy.parcel.wait").Single().Buckets.Keys); // the 5-minute target
    }

    [Fact]
    public async Task A_repeated_event_is_counted_once()
    {
        var payment = await platform.PayAsync();
        await platform.TrackingForBookingAsync((await platform.BookingForAsync(payment.PaymentReference)).BookingId);
        await Wait.UntilAsync(() => Task.FromResult(OldestWait == 0));
        var finished = Finished;

        // The same number again under a new event ID, which the inbox does not recognise.
        var body = System.Text.Json.Nodes.JsonNode.Parse(await platform.ScalarAsync<string>("shipment",
            "SELECT body FROM outbox WHERE correlation_id = @id", new { id = payment.CorrelationId }))!;
        body["eventId"] = Guid.CreateVersion7().ToString();
        await platform.PublishAsync("ShipmentProcessed", body.ToJsonString(), body["eventId"]!.GetValue<string>());
        await Wait.UntilAsync(async () => await platform.ScalarAsync<long>("payment",
            "SELECT COUNT(*) FROM inbox WHERE event_id = @id", new { id = body["eventId"]!.GetValue<string>() }) == 1);

        Assert.Equal(finished, Finished);
    }

    [Theory]
    [InlineData("9170", "succeeded")] // refunded, because Svalbard is outside the delivery area
    [InlineData("5003", "failed")]    // the payment was declined
    public async Task A_parcel_that_will_never_get_a_number_is_not_waiting(string recipientPostcode, string outcome)
    {
        var payment = await platform.PayAsync(recipientPostcode: recipientPostcode, outcome: outcome);
        if (outcome == "succeeded")
            await Wait.UntilAsync(async () => await platform.ScalarAsync<string>("payment",
                "SELECT status FROM payments WHERE payment_reference = @r", new { r = payment.PaymentReference }) == "Refunded");

        await Wait.UntilAsync(() => Task.FromResult(OldestWait == 0), TimeSpan.FromSeconds(10));
    }
}
