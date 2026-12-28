using System.Net;

namespace NerdyLogistics.IntegrationTests;

/// <summary>The customer page (D-30 to D-32), used over HTTP like a browser would.</summary>
[Collection("platform")]
public class CustomerPageTests(Platform platform)
{
    private async Task<string> ConsignmentNumberAsync()
    {
        var payment = await platform.PayAsync();
        var booking = await platform.BookingForAsync(payment.PaymentReference);
        return (await platform.TrackingForBookingAsync(booking.BookingId)).ConsignmentNumber;
    }

    [Fact]
    public async Task Anyone_can_track_a_parcel_and_sees_only_status_and_history()
    {
        var number = await ConsignmentNumberAsync();

        var screen = await platform.NewBrowser().OpenAsync($"/spor?nummer={number.ToLowerInvariant()}");

        Assert.Equal(HttpStatusCode.OK, screen.Status);
        Assert.Contains(number, screen.Text);
        Assert.Contains("Pakken er registrert", screen.Text);
        Assert.Contains("Sporingen er startet", screen.Text);
        Assert.DoesNotContain("bkg-", screen.Html);
        Assert.DoesNotContain("journey-", screen.Html);
        Assert.DoesNotContain("0150", screen.Text);
    }

    [Theory]
    [InlineData("NL000000000000", "Vi finner ingen pakke")]
    [InlineData("../payments", "NL og 12 siffer")]
    public async Task Unknown_or_malformed_number_gets_a_clear_answer(string number, string message)
    {
        var screen = await platform.NewBrowser().OpenAsync($"/spor?nummer={Uri.EscapeDataString(number)}");

        Assert.Equal(HttpStatusCode.OK, screen.Status);
        Assert.Contains(message, screen.Text);
    }

    [Fact]
    public async Task Tracking_is_rate_limited()
    {
        await using var host = platform.NewWebHost(("RateLimits:TrackingPerMinute", "3"));
        var browser = new Browser(host.CreateClient());

        for (var i = 0; i < 3; i++) Assert.Equal(HttpStatusCode.OK, (await browser.OpenAsync("/spor?nummer=NL000000000000")).Status);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await browser.OpenAsync("/spor?nummer=NL000000000000")).Status);
        Assert.Equal(HttpStatusCode.OK, (await browser.OpenAsync("/")).Status);
    }
}
