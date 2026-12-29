using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Dapper;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using NerdyLogistics.Booking;
using NerdyLogistics.BuildingBlocks.Messaging;
using NerdyLogistics.Payment;
using NerdyLogistics.Shipment;
using NerdyLogistics.Tests;
using NerdyLogistics.Tracking;
using NerdyLogistics.Web;
using OpenTelemetry.Metrics;
using RabbitMQ.Client;

[assembly: AssemblyFixture(typeof(NerdyLogistics.IntegrationTests.Platform))]

namespace NerdyLogistics.IntegrationTests;

public sealed record TrackingView(
    string ConsignmentNumber, string BookingId, string BookingType, string CorrelationId, string Status, List<HistoryEntry> History);

/// <summary>
/// MySQL and RabbitMQ in throwaway containers, and the four services and the customer page running in this process against them.
/// Retries are short so failure tests finish quickly.
/// </summary>
public sealed class Platform : IAsyncLifetime
{
    public const int MaxAttempts = 3;
    public static readonly string[] Queues = ["booking.payment", "shipment.booking", "tracking.shipment", "payment.compensation", "payment.shipment"];

    private readonly string _password = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
    private readonly IContainer _mysql;
    private readonly IContainer _rabbit;
    private readonly Dictionary<string, IAsyncDisposable> _hosts = [];
    private readonly Dictionary<string, HttpClient> _clients = [];
    private readonly Dictionary<string, Func<HttpMessageHandler>> _handlers = [];
    private WebHost? _web;

    public Platform()
    {
        _mysql = new ContainerBuilder("mysql:8.4.13")
            .WithEnvironment("MYSQL_ROOT_PASSWORD", _password)
            .WithEnvironment("LOCAL_DB_PASSWORD", _password)
            // Copied in, not shared: Docker Desktop shares files in a way that cannot be executed,
            // and a non-executable script is simply read by the MySQL entrypoint.
            .WithResourceMapping(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "mysql-init.sh")), FilePath.Of("/docker-entrypoint-initdb.d/init.sh"), fileMode: Unix.FileMode644)
            .WithPortBinding(3306, assignRandomHostPort: true)
            .Build();
        _rabbit = new ContainerBuilder("rabbitmq:4.2.9-management")
            .WithEnvironment("RABBITMQ_DEFAULT_USER", "nerdy")
            .WithEnvironment("RABBITMQ_DEFAULT_PASS", _password)
            .WithPortBinding(5672, assignRandomHostPort: true)
            .Build();
    }

    /// <summary>What Payment would send to the monitoring system.</summary>
    public Metrics PaymentMetrics { get; } = new();

    public HttpClient Payment => _clients["payment"];
    public HttpClient Booking => _clients["booking"];
    public HttpClient Shipment => _clients["shipment"];
    public HttpClient Tracking => _clients["tracking"];

    /// <summary>A new browser on the customer page, with its own cookies.</summary>
    public Browser NewBrowser() => new(_web!.CreateClient());

    /// <summary>A browser where a new customer has just created an account and is logged in.</summary>
    public async Task<Browser> NewCustomerAsync(string? email = null)
    {
        var browser = NewBrowser();
        var screen = await browser.SubmitAsync("/ny-konto",
            ("Name", "Kari Nordmann"), ("Email", email ?? $"kari-{Guid.NewGuid():N}@example.com"), ("Password", "korrekt hest batteri"));
        Assert.Contains("Logg ut", screen.Text);
        return browser;
    }

    /// <summary>A customer page with its own settings, such as low rate limits. The caller disposes it.</summary>
    public WebHost NewWebHost(params (string Key, string Value)[] settings) =>
        new(new Dictionary<string, string>
        {
            ["ConnectionStrings:Database"] = ConnectionString("customer", "web"),
            ["RateLimits:TrackingPerMinute"] = "10000",
            ["RateLimits:SignInPerMinute"] = "10000",
            ["Logging:LogLevel:Default"] = "Warning",
        }.Concat(settings.Select(s => KeyValuePair.Create(s.Key, s.Value))), service => _handlers[service]());

    private string ConnectionString(string service) => ConnectionString(service, service);

    private string ConnectionString(string database, string user) =>
        $"Server={_mysql.Hostname};Port={_mysql.GetMappedPublicPort(3306)};Database={database};User ID={user};Password={_password}";

    private ConnectionFactory Broker => new() { Uri = new Uri($"amqp://nerdy:{_password}@{_rabbit.Hostname}:{_rabbit.GetMappedPublicPort(5672)}/") };

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_mysql.StartAsync(), _rabbit.StartAsync());
        // Both report "started" before they accept clients, so wait until they really do.
        await Wait.UntilAsync(async () => { await using var c = new MySqlConnection(ConnectionString("tracking")); await c.OpenAsync(); return true; }, TimeSpan.FromMinutes(3));
        await Wait.UntilAsync(async () => { await using var c = await Broker.CreateConnectionAsync(); return true; }, TimeSpan.FromMinutes(2));
        foreach (var service in new[] { "payment", "booking", "shipment", "tracking" }) await StartAsync(service);
        // Consumers declare their queues on start. Tests publish directly, so wait for all four.
        await Wait.UntilAsync(async () => { foreach (var q in Queues) await QueueDepthAsync(q); return true; });
        _web = NewWebHost();
    }

    public Task StartAsync(string service) => service switch
    {
        "payment" => StartAsync<PaymentService>(service, PaymentMetrics),
        "booking" => StartAsync<BookParcel>(service),
        "shipment" => StartAsync<ProcessShipment>(service),
        "tracking" => StartAsync<StartTracking>(service),
        _ => throw new ArgumentOutOfRangeException(nameof(service)),
    };

    private Task StartAsync<TEntry>(string service, Metrics? metrics = null) where TEntry : class
    {
        var host = new ServiceHost<TEntry>(new Dictionary<string, string>
        {
            ["ConnectionStrings:Database"] = ConnectionString(service),
            ["Messaging:Uri"] = Broker.Uri.ToString(),
            ["Messaging:MaxAttempts"] = MaxAttempts.ToString(),
            ["Messaging:RetryDelayMs"] = "300",
            ["Messaging:OutboxPollMs"] = "50",
            ["Metrics:OldestWaitPollMs"] = "200",
            ["Logging:LogLevel:Default"] = "Warning",
        }, metrics);
        _clients[service] = host.CreateClient(); // Creating the client starts the service.
        _handlers[service] = host.Server.CreateHandler;
        _hosts[service] = host;
        return Task.CompletedTask;
    }

    public async Task StopAsync(string service)
    {
        await _hosts[service].DisposeAsync();
        _handlers[service] = () => throw new HttpRequestException($"{service} is stopped"); // what a caller sees over the network
        _hosts.Remove(service);
    }

    public Task StopBrokerAsync() => _rabbit.ExecAsync(["rabbitmqctl", "stop_app"]);
    public Task StartBrokerAsync() => _rabbit.ExecAsync(["rabbitmqctl", "start_app"]);

    /// <summary>Pays for one parcel, by default a 2.5 kg delivery from Oslo (0150) to Bergen (5003).</summary>
    public async Task<PaymentView> PayAsync(
        string type = "delivery", string recipientPostcode = "5003", decimal weightKg = 2.5m,
        string outcome = "succeeded", string? idempotencyKey = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/payments")
        {
            Content = JsonContent.Create(new
            {
                customerReference = "cust-test",
                bookingType = type,
                senderPostcode = "0150",
                recipientPostcode,
                weightKg,
                amountMinor = 12900,
                currency = "NOK",
                simulatedOutcome = outcome,
            }),
        };
        if (idempotencyKey is not null) request.Headers.Add("Idempotency-Key", idempotencyKey);
        var response = await Payment.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<PaymentView>())!;
    }

    public Task<BookingView> BookingForAsync(string paymentReference, TimeSpan? timeout = null) =>
        Wait.ForAsync(() => GetOrNullAsync<BookingView>(Booking, $"/bookings?paymentReference={paymentReference}"), timeout);

    public Task<ShipmentView> ShipmentForAsync(string bookingId, TimeSpan? timeout = null) =>
        Wait.ForAsync(() => GetOrNullAsync<ShipmentView>(Shipment, $"/shipments?bookingId={bookingId}"), timeout);

    /// <summary>Waits for the booking's consignment, then for tracking to start on it.</summary>
    public async Task<TrackingView> TrackingForBookingAsync(string bookingId, TimeSpan? timeout = null)
    {
        var shipment = await ShipmentForAsync(bookingId, timeout);
        return await Wait.ForAsync(() => GetOrNullAsync<TrackingView>(Tracking, $"/tracking/{shipment.ConsignmentNumber}"), timeout);
    }

    public static async Task<T?> GetOrNullAsync<T>(HttpClient client, string url) where T : class
    {
        var response = await client.GetAsync(url);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>();
    }

    public async Task<T> ScalarAsync<T>(string service, string sql, object? args = null)
    {
        await using var connection = new MySqlConnection(ConnectionString(service));
        return (await connection.ExecuteScalarAsync<T>(sql, args))!;
    }

    /// <summary>Reads the customer database, to check what is really stored about a person.</summary>
    public async Task<T> CustomerScalarAsync<T>(string sql, object? args = null)
    {
        await using var connection = new MySqlConnection(ConnectionString("customer", "web"));
        return (await connection.ExecuteScalarAsync<T>(sql, args))!;
    }

    public async Task<uint> QueueDepthAsync(string queue)
    {
        await using var connection = await Broker.CreateConnectionAsync();
        await using var channel = await connection.CreateChannelAsync();
        return (await channel.QueueDeclarePassiveAsync(queue)).MessageCount;
    }

    /// <summary>Publishes straight to the broker, like a buggy or repeating publisher would.</summary>
    public async Task PublishAsync(string eventType, string body, string messageId)
    {
        await using var connection = await Broker.CreateConnectionAsync();
        await using var channel = await connection.CreateChannelAsync(new CreateChannelOptions(true, true));
        var properties = new BasicProperties { MessageId = messageId, ContentType = "application/json", DeliveryMode = DeliveryModes.Persistent };
        await channel.BasicPublishAsync(Topology.Exchange, eventType, mandatory: true, properties, Encoding.UTF8.GetBytes(body));
    }

    /// <summary>Waits for the message to reach a dead-letter queue and returns its attempt count.</summary>
    public Task<int> DeadLetterAttemptsAsync(string queue, string messageId) => Wait.ForAsync<object>(async () =>
    {
        await using var connection = await Broker.CreateConnectionAsync();
        await using var channel = await connection.CreateChannelAsync();
        while (await channel.BasicGetAsync(Topology.DeadQueue(queue), autoAck: true) is { } message)
            if (message.BasicProperties.MessageId == messageId)
                return message.BasicProperties.Headers![EventConsumer<NerdyLogistics.BuildingBlocks.Contracts.BookingFailed>.AttemptHeader]!;
        return null;
    }).ContinueWith(t => (int)t.Result);

    public async ValueTask DisposeAsync()
    {
        if (_web is not null) await _web.DisposeAsync();
        foreach (var host in _hosts.Values) await host.DisposeAsync();
        await _mysql.DisposeAsync();
        await _rabbit.DisposeAsync();
    }

    private sealed class ServiceHost<TEntry>(Dictionary<string, string> settings, Metrics? metrics) : WebApplicationFactory<TEntry> where TEntry : class
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            foreach (var (key, value) in settings) builder.UseSetting(key, value);
            if (metrics is not null) builder.ConfigureTestServices(s => s.ConfigureOpenTelemetryMeterProvider(metrics.AddTo));
        }
    }
}

/// <summary>The customer page. Its calls to the services go to the test hosts instead of over the network.</summary>
public sealed class WebHost(IEnumerable<KeyValuePair<string, string>> settings, Func<string, HttpMessageHandler> handlerFor)
    : WebApplicationFactory<Logistics>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        foreach (var (key, value) in settings) builder.UseSetting(key, value);
        builder.ConfigureTestServices(services =>
        {
            foreach (var service in Logistics.Services)
                services.AddHttpClient(service).ConfigurePrimaryHttpMessageHandler(() => new CurrentHost(() => handlerFor(service)));
        });
    }

    // Looks the host up on every call, because some tests stop and start services.
    private sealed class CurrentHost(Func<HttpMessageHandler> current) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            new HttpMessageInvoker(current()).SendAsync(request, ct);
    }
}

public static class Wait
{
    public static async Task UntilAsync(Func<Task<bool>> probe, TimeSpan? timeout = null) =>
        await ForAsync<object>(async () => await probe() ? new object() : null, timeout);

    public static async Task<T> ForAsync<T>(Func<Task<T?>> probe, TimeSpan? timeout = null) where T : class
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(30));
        Exception? last = null;
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                if (await probe() is { } value) return value;
            }
            catch (Exception ex)
            {
                last = ex;
            }
            await Task.Delay(100);
        }
        throw new TimeoutException("Condition not met in time", last);
    }
}
