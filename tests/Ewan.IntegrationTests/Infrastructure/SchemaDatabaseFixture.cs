using Ewan.Infrastructure;
using Ewan.Infrastructure.Persistence;
using Ewan.Infrastructure.Persistence.Connection;
using Ewan.Infrastructure.Persistence.Session;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;
using Testcontainers.MySql;

namespace Ewan.IntegrationTests.Infrastructure;

/// <summary>
/// Disposable MySQL 8.0 holding the Ewan schema of record (S-002 FR-007). Every test class that needs the Ewan
/// tables uses this fixture; it is never pointed at a real Ewan database.
/// </summary>
public sealed class SchemaDatabaseFixture : IAsyncLifetime
{
    public const string SchemaFile = "ewan-schema.provisional.sql";

    private readonly MySqlContainer _container = new MySqlBuilder("mysql:8.0")
        .WithCommand("--default-authentication-plugin=mysql_native_password")
        .WithDatabase("ewan_test")
        .Build();

    public EwanConnectionString ConnectionString { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        await DockerRequirement.StartAsync(() => _container.StartAsync()).ConfigureAwait(false);
        ConnectionString = new EwanConnectionString(_container.GetConnectionString());

        var ddl = await File.ReadAllTextAsync(RepoRoot.File("db", "schema", SchemaFile)).ConfigureAwait(false);
        var loader = new MySqlConnectionStringBuilder(_container.GetConnectionString()) { AllowUserVariables = true };
        await using var connection = new MySqlConnection(loader.ConnectionString);
        await connection.OpenAsync().ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = ddl;
        await command.ExecuteNonQueryAsync().ConfigureAwait(false);
    }

    public EwanDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<EwanDbContext>();
        DependencyInjection.ConfigureEwanDbContext(options, ConnectionString, new LaravelSessionInterceptor());
        return new EwanDbContext(options.Options);
    }

    public ValueTask DisposeAsync() => _container.DisposeAsync();
}
