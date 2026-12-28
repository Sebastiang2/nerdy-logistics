using System.Net;
using System.Text.RegularExpressions;

namespace NerdyLogistics.IntegrationTests;

/// <summary>A customer pays for a delivery or a return on the customer page, and the events do the rest.</summary>
[Collection("platform")]
public class SendParcelTests(Platform platform)
{
    private static (string, string)[] Parcel(string type = "delivery", string to = "5003", string weight = "2,5", string outcome = "succeeded") =>
        [("Type", type), ("SenderPostcode", "0150"), ("RecipientPostcode", to), ("Weight", weight), ("Outcome", outcome)];

    /// <summary>Opens the receipt until it shows the text, like the page's own refresh does.</summary>
    private static Task<Screen> ReceiptAsync(Browser browser, string path, string text, TimeSpan? timeout = null) =>
        Wait.ForAsync(async () => await browser.OpenAsync(path) is var screen && screen.Text.Contains(text) ? screen : null, timeout);

    private static string PaymentReference(Screen receipt) => Regex.Match(receipt.Path, "^/kvittering/(pay-[0-9a-f]{32})$").Groups[1].Value;

    [Theory]
    [InlineData("delivery")]
    [InlineData("return")]
    public async Task Customer_pays_and_gets_a_consignment_number_that_can_be_tracked(string type)
    {
        var browser = await platform.NewCustomerAsync();
        Assert.Contains("129 kr", (await browser.OpenAsync("/send")).Text);

        var paid = await browser.SubmitAsync("/send", Parcel(type));
        var receipt = await ReceiptAsync(browser, paid.Path, "Sendingsnummer");

        var number = Regex.Match(receipt.Text, "NL[0-9]{12}").Value;
        await Wait.ForAsync(async () =>
            (await platform.NewBrowser().OpenAsync($"/spor?nummer={number}")).Text.Contains("Sporingen er startet") ? number : null);
        var booking = await platform.BookingForAsync(PaymentReference(receipt));
        Assert.Equal((type, "0150", "5003", 2.5m), (booking.BookingType, booking.SenderPostcode, booking.RecipientPostcode, booking.WeightKg));
        // The other services know the customer only by the random ID (D-32).
        Assert.Matches("^cus-[0-9a-f]{32}$", await platform.ScalarAsync<string>("booking",
            "SELECT customer_reference FROM bookings WHERE booking_id = @id", new { id = booking.BookingId }));
    }

    [Fact]
    public async Task Double_click_pays_once()
    {
        var browser = await platform.NewCustomerAsync();
        var form = await browser.OpenAsync("/send");

        var clicks = await Task.WhenAll(browser.SubmitAsync(form, Parcel()), browser.SubmitAsync(form, Parcel()));

        Assert.NotEmpty(PaymentReference(clicks[0]));
        Assert.Equal(clicks[0].Path, clicks[1].Path);
        Assert.NotEqual(clicks[0].Path, (await browser.SubmitAsync("/send", Parcel())).Path); // a new form is a new payment
    }

    [Fact]
    public async Task Form_that_is_already_used_cannot_be_reused_for_another_parcel()
    {
        var browser = await platform.NewCustomerAsync();
        var form = await browser.OpenAsync("/send");
        await browser.SubmitAsync(form, Parcel(outcome: "failed"));

        var screen = await browser.SubmitAsync(form, Parcel(to: "7010"));

        Assert.Contains("allerede brukt", screen.Text);
        Assert.NotEmpty(PaymentReference(await browser.SubmitAsync(screen, Parcel(to: "7010")))); // sending it again is a choice
    }

    [Fact]
    public async Task Declined_payment_says_that_nothing_is_sent()
    {
        var browser = await platform.NewCustomerAsync();

        var receipt = await browser.SubmitAsync("/send", Parcel(outcome: "failed"));

        Assert.Contains("Betalingen ble avvist", receipt.Text);
        Assert.DoesNotContain("http-equiv=\"refresh\"", receipt.Html);
    }

    [Theory]
    [InlineData("9170", "2.5", "utenfor området")]
    [InlineData("5003", "40", "for tung")]
    public async Task Parcel_that_cannot_be_carried_is_refunded_with_the_reason(string to, string weight, string reason)
    {
        var browser = await platform.NewCustomerAsync();

        var paid = await browser.SubmitAsync("/send", Parcel(to: to, weight: weight));
        var receipt = await ReceiptAsync(browser, paid.Path, "Pengene er betalt tilbake");

        Assert.Contains(reason, receipt.Text);
    }

    [Theory]
    [InlineData("Bergen", "2,5", "fire siffer")]
    [InlineData("5003", "tung", "vekten i kilo")]
    [InlineData("5003", "0", "vekten i kilo")]
    [InlineData("5003", "1.234,5", "vekten i kilo")]
    public async Task Invalid_details_are_explained_before_payment(string to, string weight, string message)
    {
        var browser = await platform.NewCustomerAsync();

        var screen = await browser.SubmitAsync("/send", Parcel(to: to, weight: weight));

        Assert.StartsWith("/send", screen.Path);
        Assert.Contains(message, screen.Text);
    }

    [Fact]
    public async Task Sending_needs_login_and_continues_after_it()
    {
        var browser = platform.NewBrowser();

        var login = await browser.OpenAsync("/send");
        Assert.StartsWith("/logg-inn", login.Path);
        var newAccount = WebUtility.HtmlDecode(Regex.Match(login.Html[login.Html.IndexOf("<main")..], "href=\"(/ny-konto[^\"]*)\"").Groups[1].Value);
        var after = await browser.SubmitAsync(newAccount,
            ("Name", "Kari"), ("Email", $"kari-{Guid.NewGuid():N}@example.com"), ("Password", "korrekt hest batteri"));

        Assert.Equal("/send", after.Path);
    }

    [Fact]
    public async Task Login_never_continues_to_another_site()
    {
        var after = await platform.NewBrowser().SubmitAsync("/ny-konto?returnUrl=https%3A%2F%2Fevil.example%2F",
            ("Name", "Kari"), ("Email", $"kari-{Guid.NewGuid():N}@example.com"), ("Password", "korrekt hest batteri"));

        Assert.Equal("/", after.Path);
        Assert.Contains("Logg ut", after.Text);
    }

    [Fact]
    public async Task Receipt_is_only_for_the_customer_who_paid()
    {
        var paid = await (await platform.NewCustomerAsync()).SubmitAsync("/send", Parcel());

        Assert.Equal(HttpStatusCode.NotFound, (await (await platform.NewCustomerAsync()).OpenAsync(paid.Path)).Status);
        Assert.StartsWith("/logg-inn", (await platform.NewBrowser().OpenAsync(paid.Path)).Path);
    }

    [Fact]
    public async Task Receipt_keeps_reloading_while_payment_is_down()
    {
        var browser = await platform.NewCustomerAsync();
        var paid = await browser.SubmitAsync("/send", Parcel());
        await platform.StopAsync("payment");
        try
        {
            var receipt = await browser.OpenAsync(paid.Path);
            Assert.Contains("Vi får ikke hentet kvitteringen akkurat nå", receipt.Text);
            Assert.Contains("http-equiv=\"refresh\"", receipt.Html);
        }
        finally
        {
            await platform.StartAsync("payment");
        }

        await ReceiptAsync(browser, paid.Path, "Sendingsnummer");
    }

    [Fact] // the outbox, seen by the customer
    public async Task Customer_can_pay_while_the_broker_is_down_and_gets_the_number_later()
    {
        var browser = await platform.NewCustomerAsync();
        Screen receipt;
        await platform.StopBrokerAsync();
        try
        {
            receipt = await browser.SubmitAsync("/send", Parcel());
            Assert.Contains("Betalingen er mottatt", receipt.Text);
            Assert.Contains("http-equiv=\"refresh\"", receipt.Html);
        }
        finally
        {
            await platform.StartBrokerAsync();
        }

        await ReceiptAsync(browser, receipt.Path, "Sendingsnummer", TimeSpan.FromSeconds(90));
    }
}
