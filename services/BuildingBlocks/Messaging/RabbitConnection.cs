using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace NerdyLogistics.BuildingBlocks.Messaging;

/// <summary>
/// One shared connection per service. Client auto-recovery is off: the relay and the consumers
/// rebuild their own channel and topology, so there is a single recovery path.
/// </summary>
public sealed class RabbitConnection(IOptions<MessagingOptions> options, ServiceInfo service) : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IConnection? _connection;

    /// <summary>Opens a channel on which every publish waits for the broker's confirmation.</summary>
    public async Task<IChannel> CreateChannelAsync(CancellationToken ct)
    {
        var connection = await GetAsync(ct);
        return await connection.CreateChannelAsync(
            new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), ct);
    }

    private async Task<IConnection> GetAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_connection is { IsOpen: true }) return _connection;
            if (_connection is not null) await _connection.DisposeAsync();
            _connection = null;

            return _connection = await CreateFactory(options.Value, service.Name).CreateConnectionAsync(ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    public static ConnectionFactory CreateFactory(MessagingOptions options, string clientName)
    {
        var factory = new ConnectionFactory
        {
            Uri = new Uri(options.Uri),
            ClientProvidedName = clientName,
            AutomaticRecoveryEnabled = false,
            TopologyRecoveryEnabled = false,
        };
        // Setting Uri fills in the user and password, so a password file must be applied after it.
        if (options.Password is { Length: > 0 } password) factory.Password = password;
        return factory;
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null) await _connection.DisposeAsync();
    }
}
