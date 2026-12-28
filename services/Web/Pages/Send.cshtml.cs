using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace NerdyLogistics.Web.Pages;

/// <summary>Pays for one parcel. Every form carries its own key, so sending it twice pays once.</summary>
[Authorize]
public sealed class SendModel(Logistics logistics) : PageModel
{
    private const string FourDigits = @"\A[0-9]{4}\z";

    [BindProperty, Required, RegularExpression(@"\A[a-z0-9-]{1,64}\z")]
    public string Key { get; set; } = NewKey();

    [BindProperty, Required, AllowedValues("delivery", "return")]
    public string Type { get; set; } = "delivery";

    [BindProperty, Required(ErrorMessage = "Skriv postnummeret pakken sendes fra."),
     RegularExpression(FourDigits, ErrorMessage = "Et postnummer har fire siffer.")]
    public string? SenderPostcode { get; set; }

    [BindProperty, Required(ErrorMessage = "Skriv postnummeret pakken skal til."),
     RegularExpression(FourDigits, ErrorMessage = "Et postnummer har fire siffer.")]
    public string? RecipientPostcode { get; set; }

    // Text, because a customer writes 2,5 and the number format of the server would read that as 25.
    [BindProperty, Required(ErrorMessage = "Skriv vekten i kilo.")]
    public string? Weight { get; set; }

    [BindProperty, Required, AllowedValues("succeeded", "failed")]
    public string Outcome { get; set; } = "succeeded";

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        // Only the format is checked here. Whether the parcel can be carried is Booking's decision, and it refunds if not.
        var weight = ParseWeight(Weight);
        if (Weight is not null && weight is null) ModelState.AddModelError(nameof(Weight), "Skriv vekten i kilo, for eksempel 2,5.");
        if (!ModelState.IsValid) return Page();

        var parcel = new Parcel(Type, SenderPostcode!, RecipientPostcode!, weight!.Value, Outcome);
        if (await logistics.PayAsync(User.CustomerId(), parcel, Key, ct) is { } payment) return Redirect($"/kvittering/{payment}");

        Key = NewKey();
        ModelState.AddModelError("", "Dette skjemaet er allerede brukt til en annen betaling. Trykk betal igjen for å sende denne pakken.");
        return Page();
    }

    private static string NewKey() => $"web-{Guid.NewGuid():N}";

    /// <summary>Kilos with comma or point, more than 0 and at most 1000, with at most three decimals.</summary>
    private static decimal? ParseWeight(string? text) =>
        decimal.TryParse(text?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var kilos)
        && kilos is > 0 and <= 1000 && decimal.Round(kilos, 3) == kilos ? kilos : null;
}
