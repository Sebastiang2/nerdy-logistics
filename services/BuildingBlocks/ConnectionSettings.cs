using Microsoft.Extensions.Configuration;
using MySqlConnector;

namespace NerdyLogistics.BuildingBlocks;

/// <summary>
/// Passwords can come from files instead of the connection string. In Kubernetes each password is a file
/// in <see cref="SecretsDirectory"/>, named after its configuration key: Database__Password and
/// Messaging__Password. The file wins over the connection string. Without the folder nothing changes.
/// </summary>
public static class ConnectionSettings
{
    public const string SecretsDirectory = "/run/secrets/nerdy-logistics";

    public static IConfigurationBuilder AddSecretFiles(this IConfigurationBuilder configuration, string directory = SecretsDirectory) =>
        configuration.AddKeyPerFile(directory, optional: true);

    public static string Database(IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database")
            ?? throw new InvalidOperationException("ConnectionStrings:Database is not configured");
        var builder = new MySqlConnectionStringBuilder(connectionString) { DateTimeKind = MySqlDateTimeKind.Utc };
        if (configuration["Database:Password"] is { Length: > 0 } password) builder.Password = password;
        return builder.ConnectionString;
    }
}
