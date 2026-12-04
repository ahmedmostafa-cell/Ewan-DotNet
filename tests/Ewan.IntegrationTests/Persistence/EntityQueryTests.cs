using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace Ewan.IntegrationTests.Persistence;

/// <summary>S-002 SC-002 / US1-AS3: every entity set is queryable; spatial values round-trip.</summary>
[Trait("Category", "S002")]
[Collection(EwanDatabaseGroup.Name)]
public sealed class EntityQueryTests(SchemaDatabaseFixture db) : IClassFixture<SchemaDatabaseFixture>
{
    [Fact]
    public async Task Every_entity_set_can_be_queried()
    {
        await using var ctx = db.CreateContext();
        var queried = new List<string>();

        foreach (var entityType in ctx.Model.GetEntityTypes())
        {
            var query = typeof(EntityQueryTests).GetMethod(nameof(FirstOrNoneAsync), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
                .MakeGenericMethod(entityType.ClrType);
            await (Task)query.Invoke(null, [ctx])!;
            queried.Add(entityType.ClrType.Name);
        }

        queried.Should().HaveCount(79);
    }

    [Fact]
    public async Task District_polygon_round_trips()
    {
        await using var ctx = db.CreateContext();
        var ct = TestContext.Current.CancellationToken;
        await ctx.Database.ExecuteSqlRawAsync(
            "INSERT INTO districts (id, area) VALUES (9001, ST_GeomFromText('POLYGON((46.6 24.7, 46.8 24.7, 46.8 24.9, 46.6 24.7))'))",
            ct);

        var district = await ctx.Districts.AsNoTracking().SingleAsync(d => d.Id == 9001, ct);

        district.Area.Should().NotBeNull();
        district.Area!.Coordinates.Select(c => (c.X, c.Y)).Should().Equal((46.6, 24.7), (46.8, 24.7), (46.8, 24.9), (46.6, 24.7));
    }

    private static Task<List<T>> FirstOrNoneAsync<T>(Ewan.Infrastructure.Persistence.EwanDbContext ctx)
        where T : class =>
        ctx.Set<T>().AsNoTracking().Take(1).ToListAsync(TestContext.Current.CancellationToken);
}
