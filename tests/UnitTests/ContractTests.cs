using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
using NerdyLogistics.BuildingBlocks.Contracts;

namespace NerdyLogistics.UnitTests;

/// <summary>What the services publish must match the JSON Schemas in services/contracts.</summary>
public class ContractTests
{
    public static TheoryData<string, string> Samples => new()
    {
        { "PaymentCompleted", Sample(new PaymentCompleted("pay-1", "cust-1", BookingTypes.Delivery, "0150", "5003", 2.5m)) },
        { "PaymentCompleted", Sample(new PaymentCompleted("pay-1", "cust-1", BookingTypes.Return, "5003", "0150", 0.75m)) },
        { "BookingConfirmed", Sample(new BookingConfirmed("bkg-1", "pay-1", BookingTypes.Delivery, "0150", "5003", 2.5m)) },
        { "BookingFailed", Sample(new BookingFailed("pay-1", BookingFailureReasons.OutsideDeliveryArea)) },
        { "BookingFailed", Sample(new BookingFailed("pay-1", BookingFailureReasons.OverWeightLimit)) },
        { "ShipmentProcessed", Sample(new ShipmentProcessed("NL123456789012", "bkg-1", "pay-1", BookingTypes.Delivery)) },
    };

    [Theory]
    [MemberData(nameof(Samples))]
    public void Published_event_matches_its_schema(string eventType, string json)
    {
        var result = Schema(eventType).Evaluate(JsonDocument.Parse(json).RootElement, new EvaluationOptions { RequireFormatValidation = true });
        Assert.True(result.IsValid, json);
    }

    [Fact]
    public void Schema_rejects_extra_payload_fields_so_private_data_cannot_slip_into_events()
    {
        var json = JsonNode.Parse(Sample(new BookingFailed("pay-1", BookingFailureReasons.OutsideDeliveryArea)))!;
        json["payload"]!["customerName"] = "Ola Nordmann";
        Assert.False(Schema("BookingFailed").Evaluate(JsonDocument.Parse(json.ToJsonString()).RootElement).IsValid);
    }

    [Fact]
    public void Every_event_type_has_a_schema()
    {
        var types = typeof(IEventPayload).Assembly.GetTypes().Where(t => t.IsClass && typeof(IEventPayload).IsAssignableFrom(t));
        Assert.All(types, t => Assert.True(File.Exists(SchemaPath(t.Name)), $"Missing schema for {t.Name}"));
    }

    private static string Sample<T>(T payload) where T : IEventPayload =>
        EventSerializer.Serialize(new EventEnvelope<T>(Guid.CreateVersion7(), T.EventType, T.SchemaVersion, DateTimeOffset.UtcNow, "journey-1", payload));

    // The schema library keeps a global registry and refuses to load the same schema twice.
    private static readonly ConcurrentDictionary<string, Lazy<JsonSchema>> Loaded = new();

    private static JsonSchema Schema(string eventType) =>
        Loaded.GetOrAdd(eventType, t => new Lazy<JsonSchema>(() => JsonSchema.FromFile(SchemaPath(t)))).Value;

    private static string SchemaPath(string eventType) => Path.Combine(AppContext.BaseDirectory, "contracts", $"{eventType}.v1.json");
}
