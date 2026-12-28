using System.Net;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace NerdyLogistics.IntegrationTests;

/// <summary>Customer accounts (D-31, D-32), used over HTTP like a browser would.</summary>
[Collection("platform")]
public class CustomerAccountTests(Platform platform)
{
    private const string Password = "korrekt hest batteri";
    private const string WrongLogin = "Feil e-post eller passord";

    private static string NewEmail() => $"kari-{Guid.NewGuid():N}@example.com";

    private static Task<Screen> RegisterAsync(Browser browser, string email, string name = "Kari Nordmann", string password = Password) =>
        browser.SubmitAsync("/ny-konto", ("Name", name), ("Email", email), ("Password", password));

    private static Task<Screen> LogInAsync(Browser browser, string email, string password = Password) =>
        browser.SubmitAsync("/logg-inn", ("Email", email), ("Password", password));

    [Fact]
    public async Task Customer_creates_an_account_logs_out_and_logs_in_again()
    {
        var browser = platform.NewBrowser();
        var email = NewEmail();

        var created = await RegisterAsync(browser, email, "Kari <b>Nordmann</b>");
        Assert.Equal(HttpStatusCode.OK, created.Status);
        Assert.Contains("Kari <b>Nordmann</b>", created.Text); // shown as typed, not run as HTML
        Assert.Contains("Logg ut", created.Text);

        var loggedOut = await browser.LogOutAsync();
        Assert.DoesNotContain("Nordmann", loggedOut.Text);
        Assert.Contains("Logg inn", loggedOut.Text);

        var loggedIn = await LogInAsync(browser, $" {email.ToUpperInvariant()} ");
        Assert.Contains("Nordmann", loggedIn.Text);
    }

    [Fact]
    public async Task Wrong_password_and_unknown_email_get_the_same_answer()
    {
        var email = NewEmail();
        await RegisterAsync(platform.NewBrowser(), email);

        foreach (var screen in new[]
        {
            await LogInAsync(platform.NewBrowser(), email, "feil passord her"),
            await LogInAsync(platform.NewBrowser(), NewEmail()),
        })
        {
            Assert.Contains(WrongLogin, screen.Text);
            Assert.DoesNotContain("Logg ut", screen.Text);
        }
    }

    [Fact]
    public async Task An_email_can_have_only_one_account()
    {
        var email = NewEmail();
        await RegisterAsync(platform.NewBrowser(), email);

        var second = await RegisterAsync(platform.NewBrowser(), email.ToUpperInvariant(), "En Annen");

        Assert.Contains("finnes allerede en konto", second.Text);
        Assert.DoesNotContain("Logg ut", second.Text);
    }

    [Theory]
    [InlineData("", "kari@example.com", Password, "Skriv navnet ditt")]
    [InlineData("Kari", "ikke-en-adresse", Password, "gyldig e-postadresse")]
    [InlineData("Kari", "kari@example.com", "kort", "minst 10 tegn")]
    public async Task Invalid_details_are_explained_and_no_account_is_made(string name, string email, string password, string message)
    {
        var screen = await RegisterAsync(platform.NewBrowser(), email, name, password);

        Assert.Contains(message, screen.Text);
        Assert.DoesNotContain("Logg ut", screen.Text);
    }

    [Fact]
    public async Task Only_a_hash_of_the_password_is_stored()
    {
        var email = NewEmail();
        await RegisterAsync(platform.NewBrowser(), email);

        var stored = await platform.CustomerScalarAsync<string>(
            "SELECT CONCAT_WS('|', customer_id, name, password_hash) FROM customers WHERE email = @email", new { email });

        Assert.DoesNotContain(Password, stored);
        Assert.StartsWith("cus-", stored);
    }

    [Fact]
    public async Task Login_survives_a_restart_and_works_on_every_replica()
    {
        var cookies = new CookieContainer();
        await using (var first = platform.NewWebHost())
            await RegisterAsync(Browser(first), NewEmail());

        await using var second = platform.NewWebHost();
        Assert.Contains("Logg ut", (await Browser(second).OpenAsync("/")).Text);

        Browser Browser(WebHost host) => new(host.CreateDefaultClient(new RedirectHandler(), new CookieContainerHandler(cookies)));
    }

    [Fact]
    public async Task Login_ends_after_eight_hours_also_when_it_is_used()
    {
        var clock = new Clock();
        await using var host = platform.NewWebHost();
        var browser = new Browser(host.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(clock))).CreateClient());
        await RegisterAsync(browser, NewEmail());

        clock.Ahead = TimeSpan.FromHours(5);
        Assert.Equal("/mine-pakker", (await browser.OpenAsync("/mine-pakker")).Path);
        clock.Ahead = TimeSpan.FromHours(9);
        Assert.StartsWith("/logg-inn", (await browser.OpenAsync("/mine-pakker")).Path);
    }

    private sealed class Clock : TimeProvider
    {
        public TimeSpan Ahead { get; set; }
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow + Ahead;
    }

    [Fact]
    public async Task Login_attempts_are_rate_limited()
    {
        await using var host = platform.NewWebHost(("RateLimits:SignInPerMinute", "3"));
        var browser = new Browser(host.CreateClient());
        var form = await browser.OpenAsync("/logg-inn");

        for (var i = 0; i < 3; i++)
            Assert.Contains(WrongLogin, (await browser.SubmitAsync(form, ("Email", NewEmail()), ("Password", "feil passord her"))).Text);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await browser.SubmitAsync(form, ("Email", NewEmail()), ("Password", "feil passord her"))).Status);
        Assert.Equal(HttpStatusCode.OK, (await browser.OpenAsync("/logg-inn")).Status);
    }

    [Fact]
    public async Task A_form_sent_from_another_site_is_refused()
    {
        await using var host = platform.NewWebHost();
        var client = host.CreateClient();
        var response = await client.PostAsync("/ny-konto", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Name"] = "Kari", ["Email"] = NewEmail(), ["Password"] = Password,
        }), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
