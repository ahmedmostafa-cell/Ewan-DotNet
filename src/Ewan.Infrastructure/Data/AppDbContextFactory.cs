using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.DependencyInjection;

namespace Ewan.Infrastructure.Data;

/// <summary>Options for the new schema; also the design-time factory used by <c>dotnet ef migrations</c>.</summary>
public sealed class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    /// <summary>
    /// The new schema's own EF internal services. EF otherwise shares one internal provider between contexts whose
    /// provider options match, and the MySQL type mappings (e.g. tinyint(1) = bool) are fixed by whichever context is
    /// built first — the legacy context turns that mapping off (TreatTinyAsBoolean=false), so sharing breaks one of them.
    /// </summary>
    private static readonly IServiceProvider InternalServices = new ServiceCollection()
        .AddEntityFrameworkMySql()
        .AddEntityFrameworkMySqlNetTopologySuite()
        .BuildServiceProvider();

    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.UseInternalServiceProvider(InternalServices).UseMySql(connectionString, DependencyInjection.ServerVersion, mysql =>
        {
            mysql.UseNetTopologySuite();
            mysql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName);
        });
    }

    /// <summary>Design time only: no connection is opened while generating migrations.</summary>
    public AppDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>();
        Configure(options, "Server=localhost;Database=ewan_design;User=design;Password=design");
        return new AppDbContext(options.Options);
    }
}
