using Ewan.Golden.Database;

namespace Ewan.ContractTests.Replay;

/// <summary>Harness snapshots against a real MySQL/Redis (keyless tables, typed columns, Redis key types).</summary>
[Trait("Category", "S003")]
[Collection(ReplayGroup.Name)]
public sealed class HarnessDatabaseTests(DotNetTarget target) : IClassFixture<DotNetTarget>
{
    [Fact]
    public async Task Snapshots_key_keyless_tables_by_whole_row_and_read_typed_columns()
    {
        var ct = TestContext.Current.CancellationToken;
        await target.ResetAsync(
            "INSERT INTO password_resets (email, token, created_at) VALUES ('a@x.test', 't1', NULL);" +
            "INSERT INTO sliders (id, is_active, type) VALUES (5, 2, 'provider');",
            ct);
        await using var connection = await target.OpenDatabaseAsync(ct);

        var snapshot = await DatabaseSnapshot.TakeAsync(connection, ct);

        snapshot.Tables["password_resets"].Keys.Should().Equal("a@x.test|t1|NULL");
        snapshot.Tables["sliders"]["5"]["is_active"].Should().Be("2");
        snapshot.Tables.Should().NotContainKey("migrations");
    }

    [Fact]
    public async Task Redis_snapshot_reads_strings_and_marks_other_types()
    {
        var ct = TestContext.Current.CancellationToken;
        await target.ResetAsync("", ct);
        await target.Redis.GetDatabase(0).StringSetAsync("plain", "v");
        await target.Redis.GetDatabase(1).ListRightPushAsync("queue", "x");

        var snapshot = await RedisSnapshot.TakeAsync(target.Redis);

        snapshot.Values[(0, "plain")].Should().Be("v");
        snapshot.Values[(1, "queue")].Should().Be("<list>");
    }
}
