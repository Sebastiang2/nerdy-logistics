namespace NerdyLogistics.BuildingBlocks.Contracts;

// Each event has a matching JSON Schema in services/contracts. Change both together.

public interface IEventPayload
{
    static abstract string EventType { get; }
    static abstract int SchemaVersion { get; }
}

public sealed record EventEnvelope<T>(
    Guid EventId,
    string EventType,
    int SchemaVersion,
    DateTimeOffset OccurredAt,
    string CorrelationId,
    T Payload) where T : IEventPayload;

// A booking is one parcel: a delivery, or a customer's return to a shop. Several parcels are several bookings.
// Postcodes and weight only. Names and street addresses stay out of events (GDPR).

public static class BookingTypes
{
    public const string Delivery = "delivery";
    public const string Return = "return";
    public static bool IsValid(string? value) => value is Delivery or Return;
}

public static class BookingFailureReasons
{
    public const string OutsideDeliveryArea = "OUTSIDE_DELIVERY_AREA";
    public const string OverWeightLimit = "OVER_WEIGHT_LIMIT";
}

public sealed record PaymentCompleted(
    string PaymentReference,
    string CustomerReference,
    string BookingType,
    string SenderPostcode,
    string RecipientPostcode,
    decimal WeightKg) : IEventPayload
{
    public static string EventType => "PaymentCompleted";
    public static int SchemaVersion => 1;
}

public sealed record BookingConfirmed(
    string BookingId,
    string PaymentReference,
    string BookingType,
    string SenderPostcode,
    string RecipientPostcode,
    decimal WeightKg) : IEventPayload
{
    public static string EventType => "BookingConfirmed";
    public static int SchemaVersion => 1;
}

public sealed record BookingFailed(string PaymentReference, string Reason) : IEventPayload
{
    public static string EventType => "BookingFailed";
    public static int SchemaVersion => 1;
}

public sealed record ShipmentProcessed(string ConsignmentNumber, string BookingId, string PaymentReference, string BookingType) : IEventPayload
{
    public static string EventType => "ShipmentProcessed";
    public static int SchemaVersion => 1;
}
