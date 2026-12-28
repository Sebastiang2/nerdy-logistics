using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace NerdyLogistics.Web.Pages;

/// <summary>Tracking needs no account, only the consignment number (D-31).</summary>
[EnableRateLimiting(RateLimits.Tracking)]
public sealed class TrackModel(Logistics logistics) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "nummer")]
    public string? Number { get; set; }

    public TrackedParcel? Parcel { get; private set; }
    public string? Message { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(Number)) return;
        if (Logistics.ParseConsignmentNumber(Number) is not { } number)
        {
            Message = "Et sendingsnummer er NL og 12 siffer, for eksempel NL123456789012.";
            return;
        }
        Parcel = await logistics.TrackAsync(number, ct);
        if (Parcel is null) Message = "Vi finner ingen pakke med dette nummeret. Er den nettopp sendt, prøv igjen om litt.";
    }
}
