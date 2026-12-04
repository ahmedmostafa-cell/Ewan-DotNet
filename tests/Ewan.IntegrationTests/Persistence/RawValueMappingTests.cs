using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Persistence;

/// <summary>S-002 FR-003 / US2-AS3,4: raw values are preserved, never coerced.</summary>
[Trait("Category", "S002")]
[Collection(EwanDatabaseGroup.Name)]
public sealed class RawValueMappingTests(SchemaDatabaseFixture db) : IClassFixture<SchemaDatabaseFixture>
{
    [Fact]
    public async Task Tinyint_values_other_than_zero_and_one_are_preserved()
    {
        await using var ctx = db.CreateContext();
        var ct = TestContext.Current.CancellationToken;
        await ctx.Database.ExecuteSqlRawAsync("INSERT INTO sliders (id, is_active, type) VALUES (9101, 2, 'x')", ct);

        var slider = await ctx.Sliders.AsNoTracking().SingleAsync(s => s.Id == 9101, ct);

        slider.IsActive.Should().Be(2);
    }

    [Fact]
    public async Task Uuid_columns_holding_non_guid_strings_read_as_strings()
    {
        await using var ctx = db.CreateContext();
        var ct = TestContext.Current.CancellationToken;
        await ctx.Database.ExecuteSqlRawAsync(
            "INSERT INTO notifications (id, type, notifiable_type, notifiable_id, data) VALUES ('not-a-guid', 't', 'App\\\\Models\\\\User', 1, '{{}}')",
            ct);

        var notification = await ctx.Notifications.AsNoTracking().SingleAsync(n => n.Id == "not-a-guid", ct);

        notification.Id.Should().Be("not-a-guid");
    }

    [Fact]
    public async Task Zero_dates_read_without_error()
    {
        await using var ctx = db.CreateContext();
        var ct = TestContext.Current.CancellationToken;
        await ctx.Database.ExecuteSqlRawAsync("INSERT INTO countries (id, created_at) VALUES (9201, '0000-00-00 00:00:00')", ct);

        var country = await ctx.Countries.AsNoTracking().SingleAsync(c => c.Id == 9201, ct);

        country.CreatedAt.Should().Be(DateTime.MinValue);
    }
}
