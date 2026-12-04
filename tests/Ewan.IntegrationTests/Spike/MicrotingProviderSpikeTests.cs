using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Spike;

/// <summary>
/// Chosen provider (research.md spike results): Microting.EntityFrameworkCore.MySql (MySqlConnector-based).
/// Kept permanently as the regression test of the D28 session contract.
/// </summary>
[Trait("Category", "S001")]
public sealed class MicrotingProviderSpikeTests(MySqlContainerFixture mysql)
    : ProviderSpikeBase(mysql), IClassFixture<MySqlContainerFixture>
{
    protected override void UseProvider(DbContextOptionsBuilder builder, string connectionString) =>
        builder.UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0)));
}
