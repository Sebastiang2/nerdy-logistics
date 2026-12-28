using System.Net;
using System.Text.RegularExpressions;

namespace NerdyLogistics.IntegrationTests;

/// <summary>A logged-in customer finds their own parcels, and never anyone else's (D-31).</summary>
[Collection("platform")]
public class MyParcelsTests(Platform platform)
{
    private const string NoParcels = "Du har ikke sendt noen pakker ennå";

    private static Task<Screen> SendAsync(Browser browser, string to = "5003", string type = "delivery") =>
        browser.SubmitAsync("/send", ("Type", type), ("SenderPostcode", "0150"), ("RecipientPostcode", to), ("Weight", "2,5"), ("Outcome", "succeeded"));

    private static Task<Screen> MyParcelsAsync(Browser browser, Func<string, bool> ready) =>
        Wait.ForAsync(async () => await browser.OpenAsync("/mine-pakker") is var screen && ready(screen.Text) ? screen : null);

    [Fact]
    public async Task Customer_sees_their_parcels_newest_first_with_number_or_refund()
    {
        var browser = await platform.NewCustomerAsync();
        Assert.Contains(NoParcels, (await browser.OpenAsync("/mine-pakker")).Text);

        await SendAsync(browser);
        await MyParcelsAsync(browser, text => text.Contains("5003"));
        await SendAsync(browser, to: "7010", type: "return");
        await MyParcelsAsync(browser, text => text.Contains("7010"));
        await SendAsync(browser, to: "9170");
        var screen = await MyParcelsAsync(browser, text => text.Contains("9170") && Regex.Count(text, "NL[0-9]{12}") == 2);

        Assert.Matches("0150 til 9170.*0150 til 7010.*0150 til 5003", screen.Text);
        Assert.Contains("Retur", screen.Text);
        Assert.Contains("utenfor området", screen.Text);
        var number = Regex.Match(screen.Text, "NL[0-9]{12}").Value;
        Assert.Contains($"href=\"/spor?nummer={number}\"", screen.Html);
    }

    [Fact]
    public async Task Customer_never_sees_the_parcels_of_others()
    {
        var sender = await platform.NewCustomerAsync();
        await SendAsync(sender);
        await MyParcelsAsync(sender, text => text.Contains("NL"));

        Assert.Contains(NoParcels, (await (await platform.NewCustomerAsync()).OpenAsync("/mine-pakker")).Text);
        Assert.StartsWith("/logg-inn", (await platform.NewBrowser().OpenAsync("/mine-pakker")).Path);
    }

    [Fact]
    public async Task Parcels_are_listed_while_shipment_is_down()
    {
        var browser = await platform.NewCustomerAsync();
        Screen receipt;
        await platform.StopAsync("shipment");
        try
        {
            receipt = await SendAsync(browser);
            var screen = await MyParcelsAsync(browser, text => text.Contains("0150 til 5003"));
            Assert.Equal(HttpStatusCode.OK, screen.Status);
            Assert.Contains("Sendingsnummeret kommer", screen.Text);
            Assert.Contains("Betalingen er mottatt", (await browser.OpenAsync(receipt.Path)).Text);
        }
        finally
        {
            await platform.StartAsync("shipment");
        }

        await MyParcelsAsync(browser, text => Regex.IsMatch(text, "NL[0-9]{12}"));
    }
}
