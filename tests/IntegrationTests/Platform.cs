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
using MySqlConnector;
using NerdyLogistics.Booking;
using NerdyLogistics.BuildingBlocks.Messaging;
using NerdyLogistics.Payment;
using NerdyLogistics.Shipment;
using NerdyLogistics.Tracking;
using RabbitMQ.Client;

[assembly: AssemblyFixture(typeof(NerdyLogistics.IntegrationTests.Platform))]
// All end-to-end tests live in one class, so xUnit runs them one at a time. Keep it that way:
// they share one broker and some of them stop services or the broker.

namespace NerdyLogistics.IntegrationTests;

public sealed record TrackingView(
    string ConsignmentNumber, string BookingId, string BookingType, string CorrelationId, string Status, List<HistoryEntry> History);

/// <summary>
/// MySQL and RabbitMQ in throwaway containers, and the four services running in this process against them.
/// Retries are short so failure tests finish quickly.
/// </summary>
public sealed class Platform : IAsyncLifetime
{
    public const int MaxAttempts = 3;
    public static readonly string[] Queues = ["booking.payment", "shipment.booking", "tracking.shipment", "payment.compensation"];

    private readonly string _password = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
    private readonly IContainer _mysql;
    private readonly IContainer _rabbit;
    private readonly Dictionary<string, IAsyncDisposable> _hosts = [];
    private readonly Dictionary<string, HttpClient> _clients = [];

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

    public HttpClient Payment => _clients["payment"];
    public HttpClient Booking => _clients["booking"];
    public HttpClient Shipment => _clients["shipment"];
    public HttpClient Tracking => _clients["tracking"];

    private string ConnectionString(string service) =>
        $"Server={_mysql.Hostname};Port={_mysql.GetMappedPublicPort(3306)};Database={service};User ID={service};Password={_password}";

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
    }

    public Task StartAsync(string service) => service switch
    {
        "payment" => StartAsync<PaymentService>(service),
        "booking" => StartAsync<BookParcel>(service),
        "shipment" => StartAsync<ProcessShipment>(service),
        "tracking" => StartAsync<StartTracking>(service),
        _ => throw new ArgumentOutOfRangeException(nameof(service)),
    };

    private Task StartAsync<TEntry>(string service) where TEntry : class
    {
        var host = new ServiceHost<TEntry>(new Dictionary<string, string>
        {
            ["ConnectionStrings:Database"] = ConnectionString(service),
            ["Messaging:Uri"] = Broker.Uri.ToString(),
            ["Messaging:MaxAttempts"] = MaxAttempts.ToString(),
            ["Messaging:RetryDelayMs"] = "300",
            ["Messaging:OutboxPollMs"] = "50",
            ["Logging:LogLevel:Default"] = "Warning",
        });
        _clients[service] = host.CreateClient(); // Creating the client starts the service.
        _hosts[service] = host;
        return Task.CompletedTask;
    }

    public async Task StopAsync(string service)
    {
        await _hosts[service].DisposeAsync();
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
        foreach (var host in _hosts.Values) await host.DisposeAsync();
        await _mysql.DisposeAsync();
        await _rabbit.DisposeAsync();
    }

    private sealed class ServiceHost<TEntry>(Dictionary<string, string> settings) : WebApplicationFactory<TEntry> where TEntry : class
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            foreach (var (key, value) in settings) builder.UseSetting(key, value);
        }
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
