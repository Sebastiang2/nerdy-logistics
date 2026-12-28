using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace NerdyLogistics.Web.Pages;

/// <summary>Shown for every failed request. The status code decides the text and is kept.</summary>
[IgnoreAntiforgeryToken] // A failed form post is run again as a post to this page.
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ErrorModel : PageModel
{
    public string Heading { get; private set; } = "";
    public string Advice { get; private set; } = "";

    public void OnGet() => Describe();
    public void OnPost() => Describe();

    private void Describe() => (Heading, Advice) = Response.StatusCode switch
    {
        404 => ("Siden finnes ikke", "Sjekk adressen, eller start fra forsiden."),
        429 => ("For mange forsøk", "Vent et minutt og prøv igjen."),
        503 => ("Tjenesten er utilgjengelig akkurat nå", "Vi jobber med saken. Prøv igjen om litt."),
        400 => ("Skjemaet er utløpt", "Gå tilbake, last siden på nytt og prøv igjen."),
        _ => ("Noe gikk galt", "Prøv igjen om litt."),
    };
}
