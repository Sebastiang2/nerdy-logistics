using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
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

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy(RateLimits.Tracking, RateLimits.PerCaller("RateLimits:TrackingPerMinute", 30));
});
// A service that is down gives "try again soon" (503) instead of a server error.
builder.Services.Configure<ExceptionHandlerOptions>(o =>
{
    o.ExceptionHandlingPath = "/feil";
    o.StatusCodeSelector = e => e is HttpRequestException or TaskCanceledException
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
app.MapRazorPages();
await app.MigrateAndRunAsync(typeof(Logistics).Assembly);

namespace NerdyLogistics.Web
{
    public static class RateLimits
    {
        public const string Tracking = "tracking";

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
