using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Ewan.IntegrationTests.Persistence;

/// <summary>S-002 FR-006: the EF model equals the schema of record — tables, columns, types, nullability, keys.</summary>
[Trait("Category", "S002")]
[Collection(EwanDatabaseGroup.Name)]
public sealed class SchemaDriftTests(SchemaDatabaseFixture db) : IClassFixture<SchemaDatabaseFixture>
{
    private const string UnmappedLaravelTable = "migrations";

    [Fact]
    public async Task Every_table_is_mapped_and_no_mapped_table_is_missing()
    {
        await using var ctx = db.CreateContext();
        var live = await LiveColumnsAsync(ctx);

        var liveTables = live.Select(c => c.Table).Distinct().Where(t => t != UnmappedLaravelTable).Order().ToList();
        var mappedTables = ctx.Model.GetEntityTypes().Select(e => e.GetTableName()!).Order().ToList();

        mappedTables.Should().Equal(liveTables);
    }

    [Fact]
    public async Task Every_column_matches_name_type_and_nullability()
    {
        await using var ctx = db.CreateContext();
        var live = (await LiveColumnsAsync(ctx)).Where(c => c.Table != UnmappedLaravelTable).ToList();

        var mapped = ctx.Model.GetEntityTypes()
            .SelectMany(e =>
            {
                var table = StoreObjectIdentifier.Table(e.GetTableName()!);
                return e.GetProperties().Select(p => new Column(
                    table.Name,
                    p.GetColumnName(table)!,
                    Normalize(p.GetColumnType(table)),
                    p.IsColumnNullable(table)));
            })
            .ToList();

        mapped.Should().BeEquivalentTo(live, "every live column must be mapped with the same store type and nullability");
    }

    [Fact]
    public async Task Primary_keys_match()
    {
        await using var ctx = db.CreateContext();
        var livePk = await ctx.Database.SqlQueryRaw<KeyColumn>(
                "SELECT TABLE_NAME AS `Table`, COLUMN_NAME AS `Name` FROM information_schema.KEY_COLUMN_USAGE " +
                "WHERE TABLE_SCHEMA = DATABASE() AND CONSTRAINT_NAME = 'PRIMARY' AND TABLE_NAME <> 'migrations'")
            .ToListAsync(TestContext.Current.CancellationToken);

        var mappedPk = ctx.Model.GetEntityTypes()
            .Where(e => e.FindPrimaryKey() is not null)
            .SelectMany(e =>
            {
                var table = StoreObjectIdentifier.Table(e.GetTableName()!);
                return e.FindPrimaryKey()!.Properties.Select(p => new KeyColumn(table.Name, p.GetColumnName(table)!));
            })
            .ToList();

        mappedPk.Should().BeEquivalentTo(livePk);
    }

    [Fact]
    public async Task Keyless_entities_are_exactly_the_tables_without_a_primary_key()
    {
        await using var ctx = db.CreateContext();
        var tablesWithoutPk = await ctx.Database.SqlQueryRaw<string>(
                "SELECT t.TABLE_NAME AS `Value` FROM information_schema.TABLES t WHERE t.TABLE_SCHEMA = DATABASE() " +
                "AND t.TABLE_NAME <> 'migrations' AND NOT EXISTS (SELECT 1 FROM information_schema.TABLE_CONSTRAINTS c " +
                "WHERE c.TABLE_SCHEMA = t.TABLE_SCHEMA AND c.TABLE_NAME = t.TABLE_NAME AND c.CONSTRAINT_TYPE = 'PRIMARY KEY')")
            .ToListAsync(TestContext.Current.CancellationToken);

        var keyless = ctx.Model.GetEntityTypes().Where(e => e.FindPrimaryKey() is null).Select(e => e.GetTableName()!).ToList();

        keyless.Should().BeEquivalentTo(tablesWithoutPk);
    }

    private static async Task<List<Column>> LiveColumnsAsync(DbContext ctx)
    {
        var rows = await ctx.Database.SqlQueryRaw<LiveColumn>(
                "SELECT TABLE_NAME AS `Table`, COLUMN_NAME AS `Name`, COLUMN_TYPE AS `Type`, IS_NULLABLE AS `Nullable` " +
                "FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE()")
            .ToListAsync(TestContext.Current.CancellationToken);
        return rows.Select(r => new Column(r.Table, r.Name, Normalize(r.Type), r.Nullable == "YES")).ToList();
    }

    private static string Normalize(string? storeType) => (storeType ?? string.Empty).Trim().ToLowerInvariant();

    private sealed record Column(string Table, string Name, string Type, bool Nullable);

    public sealed record LiveColumn(string Table, string Name, string Type, string Nullable);

    public sealed record KeyColumn(string Table, string Name);
}
