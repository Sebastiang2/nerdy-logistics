using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using MySqlConnector;
using NerdyLogistics.BuildingBlocks;
using NerdyLogistics.Web;

var builder = WebApplication.CreateBuilder(args);
builder.AddCommonDefaults("web");
builder.Services.AddRazorPages();
builder.Services.AddSingleton<Logistics>();
foreach (var service in Logistics.Services)
    builder.Services.AddHttpClient(service, client =>
    {
        client.BaseAddress = new Uri(builder.Configuration[$"Services:{service}"] ?? $"http://{service}:8080");
        client.Timeout = TimeSpan.FromSeconds(5);
    });
builder.Logging.AddFilter("System.Net.Http.HttpClient", LogLevel.Warning);

builder.Services.AddSingleton<Customers>();
builder.Services.AddSingleton<IPasswordHasher<Customer>, PasswordHasher<Customer>>();
builder.Services.AddDataProtection().SetApplicationName("nerdy-logistics-web");
builder.Services.AddOptions<KeyManagementOptions>().Configure<MySqlDataSource>((o, database) => o.XmlRepository = new DatabaseKeys(database));
// The cookie is Secure whenever the page is opened over HTTPS. Behind the gateway, which ends TLS,
// step 5 (D-28) must pass that on.
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
{
    o.Cookie.Name = "nerdy-login";
    o.ExpireTimeSpan = TimeSpan.FromHours(8);
    o.SlidingExpiration = false; // 8 hours after login, also for a login in use (D-31)
    o.LoginPath = "/logg-inn";
    // One lookup per request, so a deleted account is logged out at once on every device.
    o.Events.OnValidatePrincipal = async context =>
    {
        var customers = context.HttpContext.RequestServices.GetRequiredService<Customers>();
        try
        {
            if (await customers.FindAsync(context.Principal!.CustomerId(), context.HttpContext.RequestAborted) is not null) return;
        }
        catch (MySqlException e)
        {
            context.HttpContext.RequestServices.GetRequiredService<ILogger<Customers>>().LogWarning(e, "The customer database is down, so a login could not be checked");
            // Not known to exist, so not logged in for this request. The cookie is kept for when the database is back.
            context.RejectPrincipal();
            return;
        }
        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync();
    };
});

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy(RateLimits.Tracking, RateLimits.PerCaller("RateLimits:TrackingPerMinute", 30));
    // Counts sent forms only. Opening the page is free.
    var signIn = RateLimits.PerCaller("RateLimits:SignInPerMinute", 10);
    o.AddPolicy(RateLimits.SignIn, context =>
        HttpMethods.IsPost(context.Request.Method) ? signIn(context) : RateLimitPartition.GetNoLimiter(""));
});
// A service or database that is down gives "try again soon" (503) instead of a server error.
builder.Services.Configure<ExceptionHandlerOptions>(o =>
{
    o.ExceptionHandlingPath = "/feil";
    o.StatusCodeSelector = e => e is HttpRequestException or TaskCanceledException or MySqlException
        ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status500InternalServerError;
});

var app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePagesWithReExecute("/feil");
app.Use((context, next) =>
{
    var headers = context.Response.Headers;
    headers.ContentSecurityPolicy = "default-src 'self'; form-action 'self'; frame-ancestors 'none'; base-uri 'none'";
    headers.XContentTypeOptions = "nosniff";
    headers["Referrer-Policy"] = "same-origin";
    return next();
});
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapRazorPages();
await app.MigrateAndRunAsync(typeof(Logistics).Assembly);

namespace NerdyLogistics.Web
{
    public static class RateLimits
    {
        public const string Tracking = "tracking";
        public const string SignIn = "sign-in";

        /// <summary>
        /// Limits each caller's address, per pod. Behind the gateway every request comes from the gateway's
        /// address, so step 5 (D-28) must read the caller from the header the gateway sets.
        /// </summary>
        public static Func<HttpContext, RateLimitPartition<string>> PerCaller(string setting, int defaultPerMinute) => context =>
        {
            var limit = context.RequestServices.GetRequiredService<IConfiguration>().GetValue(setting, defaultPerMinute);
            return RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = TimeSpan.FromMinutes(1) });
        };
    }
}
