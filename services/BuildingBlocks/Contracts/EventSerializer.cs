using System.Text.Json;

namespace NerdyLogistics.BuildingBlocks.Contracts;

/// <summary>The message can never be processed, so retrying it is pointless.</summary>
public sealed class InvalidEventException(string message, Exception? inner = null) : Exception(message, inner);

public static class EventSerializer
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    public static string Serialize<T>(EventEnvelope<T> envelope) where T : IEventPayload =>
        JsonSerializer.Serialize(envelope, Options);

    public static EventEnvelope<T> Deserialize<T>(ReadOnlySpan<byte> body) where T : IEventPayload
    {
        EventEnvelope<T>? envelope;
        try
        {
            envelope = JsonSerializer.Deserialize<EventEnvelope<T>>(body, Options);
        }
        catch (JsonException ex)
        {
            throw new InvalidEventException("Event does not match its contract", ex);
        }

        if (envelope is null) throw new InvalidEventException("Event is empty");
        if (envelope.EventType != T.EventType) throw new InvalidEventException($"Expected event type {T.EventType}");
        if (envelope.SchemaVersion != T.SchemaVersion) throw new InvalidEventException($"Unsupported {T.EventType} schema version");
        if (envelope.EventId == Guid.Empty) throw new InvalidEventException("Event ID is missing");
        if (string.IsNullOrWhiteSpace(envelope.CorrelationId)) throw new InvalidEventException("Correlation ID is missing");
        return envelope;
    }
}
