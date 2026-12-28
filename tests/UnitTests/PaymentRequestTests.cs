using NerdyLogistics.BuildingBlocks.Contracts;
using NerdyLogistics.Payment;

namespace NerdyLogistics.UnitTests;

public class PaymentRequestTests
{
    private static readonly PaymentRequest Valid = new("cust-1", BookingTypes.Delivery, "0150", "5003", 2.5m, 12900, "NOK");

    [Fact]
    public void Valid_delivery_is_accepted() => Assert.True(Valid.IsValid());

    [Fact]
    public void Valid_return_is_accepted() => Assert.True((Valid with { BookingType = BookingTypes.Return }).IsValid());

    [Fact]
    public void Declined_simulation_is_accepted() => Assert.True((Valid with { SimulatedOutcome = "failed" }).IsValid());

    // Payment checks the format only. A heavy parcel or a postcode outside the delivery area
    // is a valid request, and Booking turns it down (then Payment refunds it).
    [Fact]
    public void Business_rules_are_left_to_Booking() =>
        Assert.True((Valid with { RecipientPostcode = "9170", WeightKg = 40m }).IsValid());

    public static TheoryData<PaymentRequest> Invalid => new()
    {
        Valid with { AmountMinor = 0 },
        Valid with { Currency = "nok" },
        Valid with { BookingType = "pickup" },
        Valid with { SenderPostcode = "OSLO" },
        Valid with { RecipientPostcode = "500" },
        Valid with { WeightKg = 0m },
        Valid with { WeightKg = 1000.5m },
        Valid with { WeightKg = 2.0001m },
        Valid with { CustomerReference = "has space" },
        Valid with { SimulatedOutcome = "maybe" },
    };

    [Theory]
    [MemberData(nameof(Invalid))]
    public void Invalid_request_is_rejected(PaymentRequest request) => Assert.False(request.IsValid());
}
