using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace NerdyLogistics.Web.Pages;

[EnableRateLimiting(RateLimits.SignIn)]
public sealed class RegisterModel(Customers customers, ILogger<RegisterModel> logger) : PageModel
{
    /// <summary>The page that asked for a login. Followed only within this site.</summary>
    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    [BindProperty, Required(ErrorMessage = "Skriv navnet ditt."), StringLength(100, ErrorMessage = "Navnet er for langt.")]
    public string? Name { get; set; }

    [BindProperty, Required(ErrorMessage = "Skriv e-posten din."), StringLength(254, ErrorMessage = "E-posten er for lang."),
     EmailAddress(ErrorMessage = "Skriv en gyldig e-postadresse.")]
    public string? Email { get; set; }

    [BindProperty, Required(ErrorMessage = "Velg et passord."),
     StringLength(128, MinimumLength = 10, ErrorMessage = "Passordet må ha minst 10 tegn og høyst 128.")]
    public string? Password { get; set; }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) return Page();
        if (await customers.CreateAsync(Name!, Email!, Password!, ct) is not { } customer)
        {
            ModelState.AddModelError("", "Det finnes allerede en konto med denne e-posten. Logg inn i stedet.");
            return Page();
        }
        logger.LogInformation("Created account {CustomerId}", customer.CustomerId);
        await HttpContext.SignInAsync(customer.ToPrincipal());
        return LocalRedirect(Url.IsLocalUrl(ReturnUrl) ? ReturnUrl! : "/");
    }
}
