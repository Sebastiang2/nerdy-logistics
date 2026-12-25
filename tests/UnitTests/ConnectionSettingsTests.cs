using Microsoft.Extensions.Configuration;
using MySqlConnector;
using NerdyLogistics.BuildingBlocks;
using NerdyLogistics.BuildingBlocks.Messaging;

namespace NerdyLogistics.UnitTests;

// In Kubernetes each password arrives as a file named after its configuration key (D-22).
// docker compose and the acceptance tests still put the password in the connection string.
public sealed class ConnectionSettingsTests : IDisposable
{
    private const string DatabaseWithPassword = "Server=db;Database=payment;User ID=payment;Password=inline";
    private const string DatabaseWithoutPassword = "Server=db;Database=payment;User ID=payment";
    private readonly string _secrets = Directory.CreateTempSubdirectory("nerdy-secrets-").FullName;

    public void Dispose() => Directory.Delete(_secrets, recursive: true);

    private void SecretFile(string name, string value) => File.WriteAllText(Path.Combine(_secrets, name), value);

    private IConfiguration Configuration(params (string Key, string Value)[] settings) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Select(s => KeyValuePair.Create(s.Key, (string?)s.Value)))
            .AddSecretFiles(_secrets)
            .Build();

    private MySqlConnectionStringBuilder Database(string connectionString) =>
        new(ConnectionSettings.Database(Configuration(("ConnectionStrings:Database", connectionString))));

    private ConnectionFactoryView Broker(string uri) =>
        new(RabbitConnection.CreateFactory(
            Configuration(("Messaging:Uri", uri)).GetSection("Messaging").Get<MessagingOptions>()!, "payment"));

    [Fact]
    public void Azure_connection_string_from_the_chart_is_accepted_by_the_driver()
    {
        // The exact string helm/values/dev-azure gives the services (D-27). An unknown keyword would throw.
        var database = Database("Server=db;Port=3306;Database=payment;User ID=payment;SslMode=VerifyFull;Skip Certificate Revocation Check=true");
        Assert.Equal(MySqlSslMode.VerifyFull, database.SslMode);
        Assert.True(database.SkipCertificateRevocationCheck);
    }

    [Fact]
    public void Database_password_file_replaces_the_password_in_the_connection_string()
    {
        SecretFile("Database__Password", "from-file\n");
        var database = Database(DatabaseWithPassword);
        Assert.Equal("from-file", database.Password);
        Assert.Equal("payment", database.UserID);
    }

    [Fact]
    public void Database_password_file_completes_a_connection_string_without_one()
    {
        SecretFile("Database__Password", "from-file");
        Assert.Equal("from-file", Database(DatabaseWithoutPassword).Password);
    }

    [Fact]
    public void Without_a_password_file_the_connection_string_is_used_as_it_is() =>
        Assert.Equal("inline", Database(DatabaseWithPassword).Password);

    [Fact]
    public void Database_times_are_read_as_utc() =>
        Assert.Equal(MySqlDateTimeKind.Utc, Database(DatabaseWithPassword).DateTimeKind);

    [Fact]
    public void Missing_connection_string_is_reported() =>
        Assert.Throws<InvalidOperationException>(() => ConnectionSettings.Database(Configuration()));

    [Fact]
    public void Missing_secrets_folder_is_ignored()
    {
        Directory.Delete(_secrets);
        Assert.Equal("inline", Database(DatabaseWithPassword).Password);
        Directory.CreateDirectory(_secrets);
    }

    [Fact]
    public void Broker_password_file_replaces_the_password_in_the_uri()
    {
        SecretFile("Messaging__Password", "from-file\n");
        var broker = Broker("amqp://nerdy:inline@rabbitmq:5672/");
        Assert.Equal(("nerdy", "from-file", "rabbitmq", 5672), (broker.User, broker.Password, broker.Host, broker.Port));
    }

    [Fact]
    public void Without_a_password_file_the_broker_uri_is_used_as_it_is() =>
        Assert.Equal("inline", Broker("amqp://nerdy:inline@rabbitmq:5672/").Password);

    [Fact]
    public void Broker_connection_is_named_after_the_service() =>
        Assert.Equal("payment", Broker("amqp://nerdy:inline@rabbitmq:5672/").ClientName);

    private sealed record ConnectionFactoryView(string User, string Password, string Host, int Port, string? ClientName)
    {
        public ConnectionFactoryView(RabbitMQ.Client.ConnectionFactory f)
            : this(f.UserName, f.Password, f.HostName, f.Port, f.ClientProvidedName) { }
    }
}
