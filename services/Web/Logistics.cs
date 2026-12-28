using System.Net;
using System.Text.RegularExpressions;

namespace NerdyLogistics.Web;

public sealed record ParcelEvent(string Status, DateTime OccurredAt);

/// <summary>What the page may show about a parcel to anyone who has its consignment number (D-31).</summary>
public sealed record TrackedParcel(string ConsignmentNumber, string Status, IReadOnlyList<ParcelEvent> History);

/// <summary>One parcel, as the customer entered it. The payment is simulated, so the customer also picks its outcome.</summary>
public sealed record Parcel(string Type, string SenderPostcode, string RecipientPostcode, decimal WeightKg, string Outcome);

public enum ReceiptState { Unavailable, Declined, Waiting, Sent, Refunding, Refunded }

/// <summary>Where a payment has come in the event flow, as seen by the customer.</summary>
public sealed record Receipt(ReceiptState State, string? ConsignmentNumber = null, string? FailureReason = null);

/// <summary>One line in "my parcels". Without a number, the parcel was refunded or its shipment is not made yet.</summary>
public sealed record MyParcel(
    string Type, string SenderPostcode, string RecipientPostcode, decimal WeightKg, DateTime CreatedAt, string? FailureReason, string? ConsignmentNumber);

/// <summary>The customer page's calls to the four services. They stay private: only this page is public (D-30).</summary>
public sealed partial class Logistics(IHttpClientFactory clients, ILogger<Logistics> logger)
{
    private sealed record Payment(string PaymentReference, string CustomerReference, string Status);
    private sealed record Booking(
        string BookingId, string BookingType, string SenderPostcode, string RecipientPostcode, decimal WeightKg,
        string Status, string? FailureReason, DateTime CreatedAt);
    private sealed record Shipment(string BookingId, string ConsignmentNumber);

    /// <summary>The same price for every parcel, in øre. Synthetic business rule. The browser never sends a price.</summary>
    public const int PriceMinor = 12900;

    public static readonly string[] Services = ["payment", "booking", "shipment", "tracking"];

    /// <summary>Cleans up what a customer typed. Null when it cannot be a consignment number.</summary>
    public static string? ParseConsignmentNumber(string value)
    {
        var number = value.Replace(" ", "").ToUpperInvariant();
        return ConsignmentNumber().IsMatch(number) ? number : null;
    }

    /// <summary>
    /// Pays for the parcel and returns the payment reference. The same key always gives the same payment.
    /// Null when the key was already used for a different parcel.
    /// </summary>
    public async Task<string?> PayAsync(string customerId, Parcel parcel, string idempotencyKey, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/payments")
        {
            Content = JsonContent.Create(new
            {
                customerReference = customerId,
                bookingType = parcel.Type,
                parcel.SenderPostcode,
                parcel.RecipientPostcode,
                parcel.WeightKg,
                amountMinor = PriceMinor,
                currency = "NOK",
                simulatedOutcome = parcel.Outcome,
            }),
        };
        request.Headers.Add("Idempotency-Key", idempotencyKey);
        using var response = await clients.CreateClient("payment").SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.Conflict) return null;
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<Payment>(ct))!.PaymentReference;
    }

    /// <summary>Null when the payment does not exist or belongs to someone else.</summary>
    public async Task<Receipt?> ReceiptAsync(string customerId, string paymentReference, CancellationToken ct)
    {
        Payment? payment = null;
        try
        {
            payment = await GetAsync<Payment>("payment", $"/payments/{paymentReference}", ct);
            if (payment?.CustomerReference != customerId) return null;
            if (payment.Status == "Failed") return new(ReceiptState.Declined);
            var booking = await GetAsync<Booking>("booking", $"/bookings?paymentReference={paymentReference}", ct);
            if (booking is null) return new(ReceiptState.Waiting);
            if (booking.Status == "Failed")
                return new(payment.Status == "Refunded" ? ReceiptState.Refunded : ReceiptState.Refunding, FailureReason: booking.FailureReason);
            var shipment = await GetAsync<Shipment>("shipment", $"/shipments?bookingId={booking.BookingId}", ct);
            return shipment is null ? new(ReceiptState.Waiting) : new(ReceiptState.Sent, shipment.ConsignmentNumber);
        }
        catch (Exception e) when (IsDown(e, ct))
        {
            logger.LogWarning(e, "A service is down, so receipt {PaymentReference} is not complete", paymentReference);
            // Once the money is taken the event is stored, so a service that is down only means a longer wait.
            return new(payment is null ? ReceiptState.Unavailable : ReceiptState.Waiting);
        }
    }

    /// <summary>The customer's newest parcels. Shipment only adds the numbers, so the list also works while it is down.</summary>
    public async Task<IReadOnlyList<MyParcel>> MyParcelsAsync(string customerId, CancellationToken ct)
    {
        var bookings = (await GetAsync<List<Booking>>("booking", $"/customers/{customerId}/bookings", ct))!;
        var numbers = new Dictionary<string, string>();
        var confirmed = bookings.Where(b => b.Status == "Confirmed").Select(b => $"bookingId={b.BookingId}").ToList();
        if (confirmed.Count > 0)
        {
            try
            {
                var shipments = await GetAsync<List<Shipment>>("shipment", $"/shipments/by-bookings?{string.Join('&', confirmed)}", ct);
                numbers = shipments!.ToDictionary(s => s.BookingId, s => s.ConsignmentNumber);
            }
            catch (Exception e) when (IsDown(e, ct))
            {
                logger.LogWarning(e, "Shipment is down, so parcels are listed without their numbers");
            }
        }
        return [.. bookings.Select(b => new MyParcel(b.BookingType, b.SenderPostcode, b.RecipientPostcode, b.WeightKg, b.CreatedAt,
            b.FailureReason, numbers.GetValueOrDefault(b.BookingId)))];
    }

    private static bool IsDown(Exception e, CancellationToken ct) =>
        e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested;

    public Task<TrackedParcel?> TrackAsync(string consignmentNumber, CancellationToken ct) =>
        GetAsync<TrackedParcel>("tracking", $"/tracking/{consignmentNumber}", ct);

    private async Task<T?> GetAsync<T>(string service, string path, CancellationToken ct) where T : class
    {
        using var response = await clients.CreateClient(service).GetAsync(path, ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(ct);
    }

    [GeneratedRegex(@"\ANL[0-9]{12}\z")]
    private static partial Regex ConsignmentNumber();
}
