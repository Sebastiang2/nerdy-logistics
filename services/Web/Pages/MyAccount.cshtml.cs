using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace NerdyLogistics.Web.Pages;

/// <summary>Shows customers what is stored about them and lets them delete it (D-32).</summary>
[Authorize, EnableRateLimiting(RateLimits.SignIn)]
public sealed class MyAccountModel(Customers customers, ILogger<MyAccountModel> logger) : PageModel
{
    public CustomerData Stored { get; private set; } = null!;

    [BindProperty, Required(ErrorMessage = "Skriv passordet ditt."), StringLength(128, ErrorMessage = "Passordet er for langt.")]
    public string? Password { get; set; }

    public override async Task OnPageHandlerExecutionAsync(PageHandlerExecutingContext context, PageHandlerExecutionDelegate next)
    {
        if (await customers.FindAsync(User.CustomerId(), HttpContext.RequestAborted) is not { } stored)
        {
            context.Result = Redirect("/logg-inn"); // deleted a moment ago, in another tab
            return;
        }
        Stored = stored;
        await next();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) return Page();
        if (!await customers.DeleteAsync(Stored.CustomerId, Password!, ct))
        {
            ModelState.AddModelError(nameof(Password), "Feil passord. Kontoen er ikke slettet.");
            return Page();
        }
        logger.LogInformation("Deleted account {CustomerId}", Stored.CustomerId);
        await HttpContext.SignOutAsync();
        return Redirect("/konto-slettet");
    }
}
