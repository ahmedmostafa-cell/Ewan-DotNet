using Ewan.Golden;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Persistence;

/// <summary>Spec S-004 US3: a reset leaves every table empty, then exactly the requested seed.</summary>
[Trait("Category", "S004")]
[Collection(EwanDatabaseGroup.Name)]
public sealed class SharedDatabaseResetTests(SchemaDatabaseFixture db) : IClassFixture<SchemaDatabaseFixture>
{
    [Fact]
    public async Task Reset_removes_rows_written_before_it_and_loads_only_the_seed()
    {
        var ct = TestContext.Current.CancellationToken;
        await using (var ctx = db.CreateContext())
        {
            await ctx.Database.ExecuteSqlRawAsync("INSERT INTO countries (id) VALUES (7001), (7002)", ct);
            await ctx.Database.ExecuteSqlRawAsync("INSERT INTO colors (id, hex) VALUES (7001, '#123456')", ct);
        }

        await SharedMySql.ResetAsync(db.ConnectionString.Value, "INSERT INTO countries (id) VALUES (1);");

        await using var after = db.CreateContext();
        (await after.Countries.Select(c => c.Id).ToListAsync(ct)).Should().Equal(1UL);
        (await after.Colors.CountAsync(ct)).Should().Be(0);
    }
}
