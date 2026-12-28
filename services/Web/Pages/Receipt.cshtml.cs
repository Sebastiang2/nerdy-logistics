using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace NerdyLogistics.Web.Pages;

/// <summary>Follows the payment through the events until there is a consignment number or a refund.</summary>
[Authorize]
public sealed class ReceiptModel(Logistics logistics) : PageModel
{
    public Receipt Receipt { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync(string payment, CancellationToken ct)
    {
        if (await logistics.ReceiptAsync(User.CustomerId(), payment, ct) is not { } receipt) return NotFound();
        Receipt = receipt;
        return Page();
    }
}
