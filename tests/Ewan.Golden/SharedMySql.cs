using MySqlConnector;
using Respawn;
using Testcontainers.MySql;

namespace Ewan.Golden;

/// <summary>
/// One MySQL 8.0 container per test run with the schema of record loaded once (design D17, spec S-004). Each test
/// class / scenario calls <see cref="ResetAsync"/>: Respawn deletes every row, then the requested seed is loaded.
/// Classes that use it must be serialised (one xUnit collection per project). The container is removed by the
/// Testcontainers resource reaper (Ryuk) when the test process exits — do not set TESTCONTAINERS_RYUK_DISABLED.
/// </summary>
public static class SharedMySql
{
    public const string Database = "ewan_test";

    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static MySqlContainer? container;
    private static Respawner? respawner;

    /// <summary>Connection string (root) to the shared database; starts the container and loads the schema on first use.</summary>
    public static async Task<string> ConnectionStringAsync(string schemaSql, Func<Func<Task>, Task>? startGuard = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(schemaSql);
        await Gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (container is null)
            {
                var created = new MySqlBuilder(RecordingEnvironment.MySqlImage)
                    .WithCommand("--default-authentication-plugin=mysql_native_password")
                    .WithUsername("root")
                    .WithDatabase(Database)
                    .Build();
                await (startGuard ?? (start => start()))(() => created.StartAsync()).ConfigureAwait(false);
                await ExecuteAsync(created.GetConnectionString(), schemaSql).ConfigureAwait(false);
                container = created;
            }

            return container.GetConnectionString();
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>Deletes all rows (Respawn) and loads <paramref name="seedSql"/>.</summary>
    public static async Task ResetAsync(string connectionString, string seedSql)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        await using var connection = new MySqlConnection(HarnessConnection.Options(connectionString));
        await connection.OpenAsync().ConfigureAwait(false);
        respawner ??= await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.MySql,
            SchemasToInclude = [Database],
            TablesToIgnore = ["migrations"],
            // Reset AUTO_INCREMENT too: the recorder starts every scenario on a fresh database, so new rows get the
            // same ids there; without reseeding, ids drift after any test that inserted rows (S-014 finding).
            WithReseed = true,
        }).ConfigureAwait(false);
        await respawner.ResetAsync(connection).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(seedSql))
        {
            await ExecuteAsync(connectionString, seedSql).ConfigureAwait(false);
        }

        MySqlConnection.ClearAllPools();
    }

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new MySqlConnection(HarnessConnection.Options(connectionString));
        await connection.OpenAsync().ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync().ConfigureAwait(false);
    }
}
