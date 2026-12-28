using System.Net;
using System.Text.RegularExpressions;

namespace NerdyLogistics.IntegrationTests;

/// <summary>What the customer sees after a click: the address, the status and the text of the page.</summary>
public sealed record Screen(HttpStatusCode Status, string Path, string Html)
{
    /// <summary>The text a person reads, without tags and with entities decoded.</summary>
    public string Text => Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(Html, "<[^>]+>", " ")), @"\s+", " ");
}

/// <summary>Uses the customer page like a browser without JavaScript: opens pages, fills in forms and keeps cookies.</summary>
public sealed class Browser(HttpClient http)
{
    public async Task<Screen> OpenAsync(string path) => await ScreenAsync(await http.GetAsync(path));

    /// <summary>Opens a page, fills in its form and sends it, hidden fields included.</summary>
    public async Task<Screen> SubmitAsync(string path, params (string Name, string Value)[] fields) =>
        await SubmitAsync(await OpenAsync(path), fields);

    /// <summary>Sends the form on a page that is already open. Sending the same screen twice is a double click.</summary>
    public async Task<Screen> SubmitAsync(Screen screen, params (string Name, string Value)[] fields)
    {
        // The page's own form is the one inside main; the header may hold a log out button.
        var main = screen.Html[screen.Html.IndexOf("<main", StringComparison.Ordinal)..];
        var form = Regex.Match(main, "<form[^>]*method=\"post\"[^>]*>(.*?)</form>", RegexOptions.Singleline);
        Assert.True(form.Success, $"No form on {screen.Path}: {screen.Text}");
        return await PostAsync(screen.Path, form.Groups[1].Value, fields);
    }

    public async Task<Screen> LogOutAsync()
    {
        var html = (await OpenAsync("/")).Html;
        var form = Regex.Match(html, "<form[^>]*action=\"/logg-ut\"[^>]*>(.*?)</form>", RegexOptions.Singleline);
        Assert.True(form.Success, "No log out button");
        return await PostAsync("/logg-ut", form.Groups[1].Value, []);
    }

    private async Task<Screen> PostAsync(string path, string form, (string Name, string Value)[] fields)
    {
        var values = new Dictionary<string, string>();
        foreach (Match input in Regex.Matches(form, "<input[^>]*type=\"hidden\"[^>]*>"))
            values[Attribute(input.Value, "name")] = Attribute(input.Value, "value");
        foreach (var (name, value) in fields) values[name] = value;
        return await ScreenAsync(await http.PostAsync(path, new FormUrlEncodedContent(values)));
    }

    private static string Attribute(string tag, string name) =>
        WebUtility.HtmlDecode(Regex.Match(tag, $"\\b{name}=\"([^\"]*)\"").Groups[1].Value);

    private static async Task<Screen> ScreenAsync(HttpResponseMessage response) =>
        new(response.StatusCode, response.RequestMessage!.RequestUri!.PathAndQuery, await response.Content.ReadAsStringAsync());
}
