using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace NerdyLogistics.Web.Pages;

[EnableRateLimiting(RateLimits.SignIn)]
public sealed class LogInModel(Customers customers) : PageModel
{
    [BindProperty, Required(ErrorMessage = "Skriv e-posten din."), StringLength(254, ErrorMessage = "E-posten er for lang.")]
    public string? Email { get; set; }

    [BindProperty, Required(ErrorMessage = "Skriv passordet ditt."), StringLength(128, ErrorMessage = "Passordet er for langt.")]
    public string? Password { get; set; }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) return Page();
        if (await customers.LogInAsync(Email!, Password!, ct) is not { } customer)
        {
            ModelState.AddModelError("", "Feil e-post eller passord.");
            return Page();
        }
        await HttpContext.SignInAsync(customer.ToPrincipal());
        return Redirect("/");
    }
}
