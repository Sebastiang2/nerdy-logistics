using NerdyLogistics.BuildingBlocks;
using NerdyLogistics.BuildingBlocks.Contracts;
using NerdyLogistics.Payment;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults("payment");
builder.AddEventConsumer<BookingFailed, RefundFailedBooking>("payment.compensation");
builder.AddEventConsumer<ShipmentProcessed, RecordConsignment>("payment.shipment");
builder.Services.AddSingleton<ParcelWait>();
builder.Services.AddHostedService<OldestWaitPoller>();
builder.Services.AddSingleton<PaymentService>();
var app = builder.Build();

app.MapPost("/payments", async (PaymentRequest request, HttpRequest http, PaymentService payments, CancellationToken ct) =>
{
    string? key = http.Headers["Idempotency-Key"];
    if (!request.IsValid() || (key is not null && !PaymentRequest.IsReference(key))) return Results.BadRequest();

    var (result, payment) = await payments.CreateAsync(request, key, ct);
    return result switch
    {
        CreateResult.Created => Results.Created($"/payments/{payment!.PaymentReference}", payment),
        CreateResult.Repeated => Results.Ok(payment),
        _ => Results.Conflict(),
    };
});

app.MapGet("/payments/{paymentReference}", async (string paymentReference, PaymentService payments, CancellationToken ct) =>
    await payments.FindAsync(paymentReference, ct) is { } payment ? Results.Ok(payment) : Results.NotFound());

await app.RunServiceAsync(typeof(PaymentService).Assembly);
