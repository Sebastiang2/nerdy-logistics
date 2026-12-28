using System.Reflection;
using Dapper;
using MySqlConnector;

namespace NerdyLogistics.BuildingBlocks.Data;

public static class Migrator
{
    /// <summary>Applies embedded .sql files once each, in name order. Safe when several replicas start together.</summary>
    public static async Task ApplyAsync(MySqlDataSource dataSource, params Assembly[] assemblies)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        var lockName = $"migrate:{connection.Database}";
        if (await connection.ExecuteScalarAsync<int?>("SELECT GET_LOCK(@lockName, 60)", new { lockName }) != 1)
            throw new TimeoutException("Could not obtain the migration lock");

        try
        {
            await connection.ExecuteAsync(
                "CREATE TABLE IF NOT EXISTS schema_migrations (name VARCHAR(200) NOT NULL PRIMARY KEY, applied_at DATETIME(6) NOT NULL)");
            var applied = (await connection.QueryAsync<string>("SELECT name FROM schema_migrations")).ToHashSet();

            var scripts = assemblies
                .SelectMany(a => a.GetManifestResourceNames().Where(n => n.EndsWith(".sql")).Select(n => (Assembly: a, Name: n)))
                .OrderBy(s => s.Name, StringComparer.Ordinal);

            foreach (var (assembly, name) in scripts.Where(s => !applied.Contains(s.Name)))
            {
                using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!);
                await connection.ExecuteAsync(await reader.ReadToEndAsync());
                await connection.ExecuteAsync("INSERT INTO schema_migrations VALUES (@name, UTC_TIMESTAMP(6))", new { name });
            }
        }
        finally
        {
            await connection.ExecuteAsync("DO RELEASE_LOCK(@lockName)", new { lockName });
        }
    }
}
