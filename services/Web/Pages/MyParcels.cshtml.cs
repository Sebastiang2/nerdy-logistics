using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace NerdyLogistics.Web.Pages;

/// <summary>The customer ID always comes from the login, never from the address, so nobody can ask for another's parcels.</summary>
[Authorize]
public sealed class MyParcelsModel(Logistics logistics) : PageModel
{
    public IReadOnlyList<MyParcel> Parcels { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken ct) => Parcels = await logistics.MyParcelsAsync(User.CustomerId(), ct);
}
