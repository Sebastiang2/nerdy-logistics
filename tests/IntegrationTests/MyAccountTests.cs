using System.Text.RegularExpressions;

namespace NerdyLogistics.IntegrationTests;

/// <summary>GDPR on the customer page: customers see what is stored about them and can delete it (D-32).</summary>
[Collection("platform")]
public class MyAccountTests(Platform platform)
{
    private const string Password = "korrekt hest batteri";

    private async Task<(Browser Browser, string Email)> NewCustomerAsync(string? email = null)
    {
        var browser = platform.NewBrowser();
        email ??= $"kari-{Guid.NewGuid():N}@example.com";
        var screen = await browser.SubmitAsync("/ny-konto", ("Name", "Kari Nordmann"), ("Email", email), ("Password", Password));
        Assert.Contains("Logg ut", screen.Text);
        return (browser, email);
    }

    private Task<string> CustomerIdAsync(string email) =>
        platform.CustomerScalarAsync<string>("SELECT customer_id FROM customers WHERE email = @email", new { email });

    [Fact]
    public async Task Customer_sees_everything_stored_about_them()
    {
        var (browser, email) = await NewCustomerAsync();

        var screen = await browser.OpenAsync("/min-konto");

        Assert.Contains("Kari Nordmann", screen.Text);
        Assert.Contains(email, screen.Text);
        Assert.Contains(await CustomerIdAsync(email), screen.Text);
        Assert.Contains($"{DateTime.UtcNow:dd.MM.yyyy}", screen.Text);
        Assert.StartsWith("/logg-inn", (await platform.NewBrowser().OpenAsync("/min-konto")).Path);
    }

    [Fact]
    public async Task Wrong_password_deletes_nothing()
    {
        var (browser, email) = await NewCustomerAsync();

        var screen = await browser.SubmitAsync("/min-konto", ("Password", "feil passord her"));

        Assert.Contains("Feil passord", screen.Text);
        Assert.NotEmpty(await CustomerIdAsync(email));
        Assert.Contains(email, (await browser.OpenAsync("/min-konto")).Text);
    }

    [Fact]
    public async Task Deleting_the_account_removes_the_person_and_keeps_only_a_random_id()
    {
        var (browser, email) = await NewCustomerAsync();
        var otherDevice = platform.NewBrowser();
        await otherDevice.SubmitAsync("/logg-inn", ("Email", email), ("Password", Password));
        var customerId = await CustomerIdAsync(email);
        var paid = await browser.SubmitAsync("/send",
            ("Type", "delivery"), ("SenderPostcode", "0150"), ("RecipientPostcode", "5003"), ("Weight", "2,5"), ("Outcome", "succeeded"));
        var number = Regex.Match((await Wait.ForAsync(async () =>
            await browser.OpenAsync(paid.Path) is var s && s.Text.Contains("Sendingsnummer") ? s : null)).Text, "NL[0-9]{12}").Value;

        var deleted = await browser.SubmitAsync("/min-konto", ("Password", Password));

        Assert.Contains("Kontoen er slettet", deleted.Text);
        Assert.DoesNotContain("Logg ut", deleted.Text);
        Assert.Equal(0, await platform.CustomerScalarAsync<long>(
            "SELECT COUNT(*) FROM customers WHERE customer_id = @customerId OR email = @email", new { customerId, email }));
        // A login on another device stops working at once.
        Assert.StartsWith("/logg-inn", (await otherDevice.OpenAsync("/mine-pakker")).Path);
        Assert.Contains("Feil e-post eller passord",
            (await platform.NewBrowser().SubmitAsync("/logg-inn", ("Email", email), ("Password", Password))).Text);
        // The parcel still arrives: the booking keeps the random ID, which now points to nobody.
        Assert.Equal(1, await platform.ScalarAsync<long>("booking",
            "SELECT COUNT(*) FROM bookings WHERE customer_reference = @customerId", new { customerId }));
        Assert.Contains(number, (await platform.NewBrowser().OpenAsync($"/spor?nummer={number}")).Text);
        // A new account with the same email starts empty.
        var (again, _) = await NewCustomerAsync(email);
        Assert.Contains("Du har ikke sendt noen pakker ennå", (await again.OpenAsync("/mine-pakker")).Text);
    }
}
