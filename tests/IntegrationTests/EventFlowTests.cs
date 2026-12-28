using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using NerdyLogistics.Booking;
using NerdyLogistics.BuildingBlocks.Contracts;
using NerdyLogistics.Payment;

namespace NerdyLogistics.IntegrationTests;

/// <summary>The acceptance tests from docs/16, run against real MySQL and RabbitMQ.</summary>
// One collection for every end-to-end test class, so xUnit runs them one at a time: they share one
// broker, and some of them stop services or the broker.
[Collection("platform")]
public class EventFlowTests(Platform platform)
{
    [Theory] // docs/16 test 1, for a delivery and for a customer's return
    [InlineData("delivery")]
    [InlineData("return")]
    public async Task Paid_parcel_flows_through_to_tracking(string type)
    {
        var payment = await platform.PayAsync(type);
        Assert.Equal("Completed", payment.Status);

        var booking = await platform.BookingForAsync(payment.PaymentReference);
        Assert.Equal(("Confirmed", type, "0150", "5003", 2.5m),
            (booking.Status, booking.BookingType, booking.SenderPostcode, booking.RecipientPostcode, booking.WeightKg));
        var shipment = await platform.ShipmentForAsync(booking.BookingId);
        var tracking = await platform.TrackingForBookingAsync(booking.BookingId);

        Assert.Matches("^NL[0-9]{12}$", shipment.ConsignmentNumber);
        Assert.Equal(shipment.ConsignmentNumber, tracking.ConsignmentNumber);
        Assert.Equal(type, tracking.BookingType);
        Assert.Equal(["ShipmentProcessed", "TrackingStarted"], tracking.History.Select(h => h.Status));
        // One journey ID follows the booking through all four services.
        Assert.All([booking.CorrelationId, shipment.CorrelationId, tracking.CorrelationId], id => Assert.Equal(payment.CorrelationId, id));

        // One trace too: every published event carries the same W3C trace ID.
        var traceIds = new List<string>();
        foreach (var service in new[] { "payment", "booking", "shipment" })
            traceIds.Add((await platform.ScalarAsync<string>(service,
                "SELECT trace_parent FROM outbox WHERE correlation_id = @id", new { id = payment.CorrelationId })).Split('-')[1]);
        Assert.Single(traceIds.Distinct());
    }

    [Fact] // docs/16 test 2, at the API
    public async Task Retried_payment_request_creates_one_payment()
    {
        var key = $"key-{Guid.NewGuid():N}";
        var payments = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => platform.PayAsync(idempotencyKey: key)));

        Assert.Single(payments.Select(p => p.PaymentReference).Distinct());
        await platform.BookingForAsync(payments[0].PaymentReference);
        Assert.Equal(1, await platform.ScalarAsync<long>("payment",
            "SELECT COUNT(*) FROM outbox WHERE correlation_id = @id", new { id = payments[0].CorrelationId }));
    }

    [Fact] // docs/16 test 2, at the broker
    public async Task Redelivered_event_does_not_create_a_second_booking()
    {
        var payment = await platform.PayAsync();
        var booking = await platform.BookingForAsync(payment.PaymentReference);
        var body = await platform.ScalarAsync<string>("payment",
            "SELECT body FROM outbox WHERE correlation_id = @id", new { id = payment.CorrelationId });
        var eventId = JsonNode.Parse(body)!["eventId"]!.GetValue<string>();

        // The same event twice, and the same payment again under a new event ID.
        await platform.PublishAsync("PaymentCompleted", body, eventId);
        await platform.PublishAsync("PaymentCompleted", body, eventId);
        var copy = JsonNode.Parse(body)!;
        copy["eventId"] = Guid.CreateVersion7().ToString();
        await platform.PublishAsync("PaymentCompleted", copy.ToJsonString(), copy["eventId"]!.GetValue<string>());

        // Booking reads its queue in order, so once a later payment is booked the copies have been handled.
        var later = await platform.PayAsync();
        await platform.BookingForAsync(later.PaymentReference);

        Assert.Equal(1, await platform.ScalarAsync<long>("booking",
            "SELECT COUNT(*) FROM bookings WHERE payment_reference = @ref", new { @ref = payment.PaymentReference }));
        await platform.TrackingForBookingAsync(booking.BookingId);
        Assert.Equal(1, await platform.ScalarAsync<long>("shipment",
            "SELECT COUNT(*) FROM shipments WHERE booking_id = @id", new { id = booking.BookingId }));
    }

    [Theory] // compensation from docs/02
    [InlineData("9170", 2.5, "OUTSIDE_DELIVERY_AREA")] // Longyearbyen, Svalbard
    [InlineData("5003", 40.0, "OVER_WEIGHT_LIMIT")]
    public async Task Parcel_that_cannot_be_carried_fails_the_booking_and_is_refunded(string recipientPostcode, double weightKg, string reason)
    {
        var payment = await platform.PayAsync(recipientPostcode: recipientPostcode, weightKg: (decimal)weightKg);

        var booking = await platform.BookingForAsync(payment.PaymentReference);
        Assert.Equal("Failed", booking.Status);
        Assert.Equal(reason, booking.FailureReason);

        var refunded = await Wait.ForAsync(async () =>
            await Platform.GetOrNullAsync<PaymentView>(platform.Payment, $"/payments/{payment.PaymentReference}") is { Status: "Refunded" } p ? p : null);
        Assert.Equal($"sim-refund-{payment.PaymentReference}", refunded.RefundId);
        Assert.Equal(0, await platform.ScalarAsync<long>("shipment",
            "SELECT COUNT(*) FROM shipments WHERE correlation_id = @id", new { id = payment.CorrelationId }));
    }

    [Fact]
    public async Task Declined_payment_publishes_nothing()
    {
        var payment = await platform.PayAsync(outcome: "failed");

        Assert.Equal("Failed", payment.Status);
        Assert.Equal(0, await platform.ScalarAsync<long>("payment",
            "SELECT COUNT(*) FROM outbox WHERE correlation_id = @id", new { id = payment.CorrelationId }));
    }

    [Fact]
    public async Task Invalid_payment_request_is_rejected()
    {
        var valid = new
        {
            customerReference = "cust-test", bookingType = "delivery", senderPostcode = "0150", recipientPostcode = "5003",
            weightKg = 2.5m, amountMinor = 100, currency = "NOK",
        };
        var badPostcode = await platform.Payment.PostAsJsonAsync("/payments", valid with { recipientPostcode = "Bergen" });
        var badType = await platform.Payment.PostAsJsonAsync("/payments", valid with { bookingType = "pickup" });
        var missingField = await platform.Payment.PostAsJsonAsync("/payments", new { customerReference = "cust-test" });

        Assert.Equal(HttpStatusCode.BadRequest, badPostcode.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badType.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, missingField.StatusCode);
    }

    [Fact] // docs/16 test 3
    public async Task Shipment_backlog_is_processed_after_restart()
    {
        BookingView[] bookings;
        await platform.StopAsync("shipment");
        try
        {
            var payments = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => platform.PayAsync()));
            bookings = await Task.WhenAll(payments.Select(p => platform.BookingForAsync(p.PaymentReference)));
            await Wait.UntilAsync(async () => await platform.QueueDepthAsync("shipment.booking") >= 5);
        }
        finally
        {
            await platform.StartAsync("shipment");
        }

        foreach (var booking in bookings) await platform.TrackingForBookingAsync(booking.BookingId);
    }

    [Fact] // docs/16 test 4, contract violation
    public async Task Malformed_event_goes_straight_to_dead_letters()
    {
        var id = Guid.CreateVersion7().ToString();
        await platform.PublishAsync("BookingConfirmed", """{"eventType":"BookingConfirmed","payload":{}}""", id);

        Assert.Equal(1, await platform.DeadLetterAttemptsAsync("shipment.booking", id));
    }

    [Fact] // docs/16 test 4, processing failure
    public async Task Failing_event_is_retried_a_bounded_number_of_times_then_dead_lettered()
    {
        var id = Guid.CreateVersion7();
        // Valid event, but there is no payment to refund, so the handler fails every time.
        var body = EventSerializer.Serialize(new EventEnvelope<BookingFailed>(
            id, "BookingFailed", 1, DateTimeOffset.UtcNow, "journey-test", new BookingFailed($"pay-unknown-{id:N}", BookingFailureReasons.OutsideDeliveryArea)));
        await platform.PublishAsync("BookingFailed", body, id.ToString());

        Assert.Equal(Platform.MaxAttempts, await platform.DeadLetterAttemptsAsync("payment.compensation", id.ToString()));
    }

    [Fact] // outbox: payments keep working while RabbitMQ is down
    public async Task Payment_is_accepted_while_the_broker_is_down_and_delivered_later()
    {
        PaymentView payment;
        await platform.StopBrokerAsync();
        try
        {
            payment = await platform.PayAsync();
            Assert.Equal(0, await platform.ScalarAsync<long>("payment",
                "SELECT COUNT(*) FROM outbox WHERE correlation_id = @id AND published_at IS NOT NULL", new { id = payment.CorrelationId }));
        }
        finally
        {
            await platform.StartBrokerAsync();
        }

        var booking = await platform.BookingForAsync(payment.PaymentReference, TimeSpan.FromSeconds(90));
        await platform.TrackingForBookingAsync(booking.BookingId, TimeSpan.FromSeconds(30));
    }
}
