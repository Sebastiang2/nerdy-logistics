using NerdyLogistics.BuildingBlocks.Contracts;

namespace NerdyLogistics.UnitTests;

/// <summary>A consumer must reject anything that is not a valid event of the type it expects.</summary>
public class EventSerializerTests
{
    private static readonly string Valid = EventSerializer.Serialize(
        new EventEnvelope<BookingConfirmed>(Guid.CreateVersion7(), "BookingConfirmed", 1, DateTimeOffset.UtcNow, "journey-1",
            new BookingConfirmed("bkg-1", "pay-1", BookingTypes.Delivery, "0150", "5003", 2.5m)));

    [Fact]
    public void Valid_event_round_trips()
    {
        var message = EventSerializer.Deserialize<BookingConfirmed>(System.Text.Encoding.UTF8.GetBytes(Valid));
        Assert.Equal("bkg-1", message.Payload.BookingId);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"eventType":"BookingConfirmed","payload":{}}""")]
    public void Malformed_event_is_rejected(string body) =>
        Assert.Throws<InvalidEventException>(() => EventSerializer.Deserialize<BookingConfirmed>(System.Text.Encoding.UTF8.GetBytes(body)));

    [Theory]
    [InlineData("\"eventType\":\"BookingConfirmed\"", "\"eventType\":\"ShipmentProcessed\"")]
    [InlineData("\"schemaVersion\":1", "\"schemaVersion\":2")]
    [InlineData("\"bookingId\":\"bkg-1\",", "")]
    public void Wrong_type_version_or_missing_field_is_rejected(string from, string to)
    {
        Assert.Contains(from, Valid);
        Assert.Throws<InvalidEventException>(() =>
            EventSerializer.Deserialize<BookingConfirmed>(System.Text.Encoding.UTF8.GetBytes(Valid.Replace(from, to))));
    }
}
