using Ewan.Application.Persistence;
using Ewan.Infrastructure;
using Ewan.Infrastructure.Persistence;
using Ewan.Infrastructure.Persistence.Connection;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace Ewan.IntegrationTests.Persistence;

/// <summary>S-002 FR-004/FR-005: one factory, Laravel session on every open (fresh and pooled), DI wiring.</summary>
[Trait("Category", "S002")]
[Collection(EwanDatabaseGroup.Name)]
public sealed class ConnectionFactoryTests(SchemaDatabaseFixture db) : IClassFixture<SchemaDatabaseFixture>
{
    [Fact]
    public async Task Pooled_reuse_reapplies_the_session_contract()
    {
        var pooled = new EwanConnectionString(new MySqlConnectionStringBuilder(db.ConnectionString.Value)
        {
            Pooling = true,
            MaximumPoolSize = 1,
        }.ConnectionString);
        var factory = new EwanConnectionFactory(pooled);
        var ct = TestContext.Current.CancellationToken;

        await using (var first = await factory.OpenAsync(ct))
        {
            await using var mutate = first.CreateCommand();
            mutate.CommandText = "SET SESSION sql_mode='STRICT_ALL_TABLES'";
            await mutate.ExecuteNonQueryAsync(ct);
        }

        await using var second = await factory.OpenAsync(ct);
        await using var read = second.CreateCommand();
        read.CommandText = "SELECT @@session.sql_mode";
        (await read.ExecuteScalarAsync(ct)).Should().Be("NO_ENGINE_SUBSTITUTION");
    }

    [Fact]
    public async Task Failed_open_disposes_and_rethrows()
    {
        var unreachable = new EwanConnectionString("Server=127.0.0.1;Port=1;Database=x;User ID=x;Password=x;Connection Timeout=1");

        var act = () => new EwanConnectionFactory(unreachable).OpenAsync(TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<MySqlException>();
    }

    [Fact]
    public async Task AddInfrastructure_resolves_context_and_factory_from_configuration()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Ewan"] = db.ConnectionString.Value })
            .Build();
        await using var provider = new ServiceCollection().AddInfrastructure(configuration).BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        var ctx = scope.ServiceProvider.GetRequiredService<EwanDbContext>();
        (await ctx.Database.CanConnectAsync(TestContext.Current.CancellationToken)).Should().BeTrue();

        await using var connection = await scope.ServiceProvider.GetRequiredService<IEwanConnectionFactory>()
            .OpenAsync(TestContext.Current.CancellationToken);
        connection.State.Should().Be(System.Data.ConnectionState.Open);
    }
}
