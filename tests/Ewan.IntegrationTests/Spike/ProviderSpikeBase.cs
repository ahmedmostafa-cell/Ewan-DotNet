using System.Data.Common;
using Ewan.Infrastructure.Persistence.Session;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Spike;

/// <summary>
/// Shared spike protocol (research.md R8): C1 EF 10 compatibility, C2 session contract on open,
/// C3 session contract re-applied on pooled reuse, C4 zero-date read. One subclass per provider candidate.
/// </summary>
public abstract class ProviderSpikeBase(MySqlContainerFixture mysql)
{
    protected MySqlContainerFixture MySql { get; } = mysql;

    /// <summary>Connection string with pooling capped at one connection, so reuse is guaranteed.</summary>
    protected string PooledConnectionString => MySql.ConnectionString + ";Pooling=true;Maximum Pool Size=1;Convert Zero Datetime=true";

    protected abstract void UseProvider(DbContextOptionsBuilder builder, string connectionString);

    /// <summary>Unpooled connection string: every open is a brand-new server session.</summary>
    protected string UnpooledConnectionString => MySql.ConnectionString + ";Pooling=false;Convert Zero Datetime=true";

    protected SpikeContext CreateContext(bool withInterceptor = true, bool pooled = true)
    {
        var builder = new DbContextOptionsBuilder<SpikeContext>();
        UseProvider(builder, pooled ? PooledConnectionString : UnpooledConnectionString);
        if (withInterceptor)
        {
            builder.AddInterceptors(new LaravelSessionInterceptor());
        }

        return new SpikeContext(builder.Options);
    }

    [Fact]
    public async Task C1_ef_core_10_maps_and_queries_an_entity()
    {
        await using var ctx = CreateContext();
        var ct = TestContext.Current.CancellationToken;
        await EnsureProbeTableAsync(ctx, ct);
        ctx.Probes.Add(new SpikeProbe { Name = "c1" });
        await ctx.SaveChangesAsync(ct);

        var found = await ctx.Probes.AsNoTracking().SingleAsync(p => p.Name == "c1", ct);

        found.Id.Should().BePositive();
    }

    [Fact]
    public async Task C2_session_contract_is_applied_on_open()
    {
        await using var ctx = CreateContext();
        var ct = TestContext.Current.CancellationToken;
        await ctx.Database.OpenConnectionAsync(ct);

        var session = await ReadSessionAsync(ctx.Database.GetDbConnection(), ct);

        session.SqlMode.Should().Be("NO_ENGINE_SUBSTITUTION");
        session.Charset.Should().BeOneOf("utf8mb3", "utf8");
        session.Collation.Should().BeOneOf("utf8mb3_unicode_ci", "utf8_unicode_ci");
    }

    [Fact]
    public async Task C3_session_contract_is_reapplied_on_pooled_reuse()
    {
        var ct = TestContext.Current.CancellationToken;
        await using (var first = CreateContext())
        {
            await first.Database.OpenConnectionAsync(ct);
            await ExecAsync(first.Database.GetDbConnection(), "SET SESSION sql_mode='STRICT_ALL_TABLES'", ct);
            await first.Database.CloseConnectionAsync();
        }

        await using var second = CreateContext();
        await second.Database.OpenConnectionAsync(ct);

        (await ReadSessionAsync(second.Database.GetDbConnection(), ct)).SqlMode.Should().Be("NO_ENGINE_SUBSTITUTION");
    }

    [Fact]
    public async Task C3_control_without_interceptor_the_server_default_mode_is_seen()
    {
        var ct = TestContext.Current.CancellationToken;
        // Fresh, unpooled session: a pooled connection may carry state left by another test (MySql.Data does not
        // reset session state on pooled reuse — see research.md spike results).
        await using var ctx = CreateContext(withInterceptor: false, pooled: false);
        await ctx.Database.OpenConnectionAsync(ct);

        (await ReadSessionAsync(ctx.Database.GetDbConnection(), ct)).SqlMode
            .Should().NotBe("NO_ENGINE_SUBSTITUTION", "otherwise C2/C3 would not prove the interceptor does anything");
    }

    [Fact]
    public async Task C4_zero_date_reads_without_throwing()
    {
        await using var ctx = CreateContext();
        var ct = TestContext.Current.CancellationToken;
        await EnsureProbeTableAsync(ctx, ct);
        await ctx.Database.ExecuteSqlRawAsync(
            "INSERT INTO spike_probe (name, created_at) VALUES ('zero', '0000-00-00 00:00:00')", ct);

        var probe = await ctx.Probes.AsNoTracking().SingleAsync(p => p.Name == "zero", ct);

        probe.CreatedAt.Should().Be(DateTime.MinValue, "Convert Zero Datetime maps a zero date to DateTime.MinValue");
    }

    private static async Task EnsureProbeTableAsync(SpikeContext ctx, CancellationToken ct) =>
        await ctx.Database.ExecuteSqlRawAsync(
            "CREATE TABLE IF NOT EXISTS spike_probe (id INT AUTO_INCREMENT PRIMARY KEY, name VARCHAR(50) NULL, created_at DATETIME NULL)",
            ct);

    private static async Task ExecAsync(DbConnection connection, string sql, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task<(string SqlMode, string Charset, string Collation)> ReadSessionAsync(DbConnection connection, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT @@session.sql_mode, @@character_set_connection, @@collation_connection";
        await using var reader = await command.ExecuteReaderAsync(ct);
        await reader.ReadAsync(ct);
        return (reader.GetString(0), reader.GetString(1), reader.GetString(2));
    }
}

public sealed class SpikeContext(DbContextOptions<SpikeContext> options) : DbContext(options)
{
    public DbSet<SpikeProbe> Probes => Set<SpikeProbe>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.Entity<SpikeProbe>(e =>
        {
            e.ToTable("spike_probe");
            e.Property(p => p.Id).HasColumnName("id");
            e.Property(p => p.Name).HasColumnName("name");
            e.Property(p => p.CreatedAt).HasColumnName("created_at");
        });
    }
}
