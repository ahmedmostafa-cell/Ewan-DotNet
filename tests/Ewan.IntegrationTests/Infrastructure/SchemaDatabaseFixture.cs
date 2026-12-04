using Ewan.Golden;
using Ewan.Infrastructure;
using Ewan.Infrastructure.Persistence;
using Ewan.Infrastructure.Persistence.Connection;
using Ewan.Infrastructure.Persistence.Session;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Infrastructure;

/// <summary>
/// Per-class view of the run's shared MySQL (design D17, S-004): the schema of record is loaded once per run; each
/// test class starts from an empty database (Respawn). Classes using it belong to <see cref="EwanDatabaseGroup"/>.
/// It is never pointed at a real Ewan database.
/// </summary>
public sealed class SchemaDatabaseFixture : IAsyncLifetime
{
    public const string SchemaFile = "ewan-schema.provisional.sql";

    public EwanConnectionString ConnectionString { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        var schema = await File.ReadAllTextAsync(RepoRoot.File("db", "schema", SchemaFile)).ConfigureAwait(false);
        var connectionString = await SharedMySql.ConnectionStringAsync(schema, DockerRequirement.StartAsync).ConfigureAwait(false);
        await SharedMySql.ResetAsync(connectionString, seedSql: "").ConfigureAwait(false);
        ConnectionString = new EwanConnectionString(connectionString);
    }

    public EwanDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<EwanDbContext>();
        DependencyInjection.ConfigureEwanDbContext(options, ConnectionString, new LaravelSessionInterceptor());
        return new EwanDbContext(options.Options);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>Serialises every test class that uses the shared database (design D17).</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class EwanDatabaseGroup
{
    public const string Name = "ewan-database";
}
