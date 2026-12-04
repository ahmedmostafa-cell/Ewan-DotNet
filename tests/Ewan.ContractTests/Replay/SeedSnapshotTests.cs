using Ewan.Golden;


namespace Ewan.ContractTests.Replay;

/// <summary>Spec S-004 SC-001/SC-004: the full seed and every overlay load in strict mode with the expected shape.</summary>
[Trait("Category", "S004")]
[Collection(ReplayGroup.Name)]
public sealed class SeedSnapshotTests(DotNetTarget target) : IClassFixture<DotNetTarget>
{
    private static readonly string Seeds = Paths.Contract("Seeds");

    [Fact]
    public async Task Full_seed_populates_every_business_table()
    {
        await target.ResetAsync(SeedLoader.Read(Seeds, "full"), TestContext.Current.CancellationToken);
        await using var connection = await target.OpenDatabaseAsync(TestContext.Current.CancellationToken);

        var empty = new List<string>();
        foreach (var table in await ScalarListAsync(connection, "SELECT TABLE_NAME FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME <> 'migrations'"))
        {
            if (await CountAsync(connection, $"SELECT COUNT(*) FROM `{table}`") == 0)
            {
                empty.Add(table);
            }
        }

        empty.Should().BeEquivalentTo(["failed_jobs", "jobs", "password_resets"], "only infrastructure tables stay empty");
        (await ScalarListAsync(connection, "SELECT DISTINCT status FROM orders ORDER BY status")).Should().BeEquivalentTo(
            ["pending", "preparing", "exit_from_the_store", "in_the_way", "delivered", "finished", "client_cancel", "provider_reject", "provider_cancel"]);
        (await ScalarListAsync(connection, "SELECT DISTINCT user_type FROM users")).Should().BeEquivalentTo(["superadmin", "admin", "client", "provider"]);
    }

    [Theory]
    [InlineData("full+sms-on", "use_sms_service", "enable")]
    [InlineData("full+shipping-city", "shipping_on", "city")]
    [InlineData("full+verification-email", "verification_type", "email")]
    [InlineData("full+no-commission", "app_percentage", null)]
    public async Task Overlays_switch_their_setting_branch(string seed, string key, string? expected)
    {
        await target.ResetAsync(SeedLoader.Read(Seeds, seed), TestContext.Current.CancellationToken);
        await using var connection = await target.OpenDatabaseAsync(TestContext.Current.CancellationToken);

        var values = await ScalarListAsync(connection, $"SELECT value FROM settings WHERE `key` = '{key}'");

        if (expected is null)
        {
            values.Should().BeEmpty();
        }
        else
        {
            values.Should().Equal(expected);
        }
    }

    private static async Task<long> CountAsync(System.Data.Common.DbConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<List<string>> ScalarListAsync(System.Data.Common.DbConnection connection, string sql)
    {
        var values = new List<string>();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }
}
