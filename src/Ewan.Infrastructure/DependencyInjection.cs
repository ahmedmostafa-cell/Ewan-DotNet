using Ewan.Application.Persistence;
using Ewan.Infrastructure.Persistence;
using Ewan.Infrastructure.Persistence.Connection;
using Ewan.Infrastructure.Persistence.Session;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Ewan.Infrastructure;

/// <summary>Service registration entry point for the Infrastructure layer (spec S-001 FR-004, S-002 FR-005).</summary>
public static class DependencyInjection
{
    /// <summary>The MySQL server line the mapping targets (provisional, design D4); fixed so startup needs no round-trip.</summary>
    public static readonly MySqlServerVersion ServerVersion = new(new Version(8, 0, 0));

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.TryAddSingleton<LaravelSessionInterceptor>();

        // Resolved lazily: hosts without a database (e.g. /health-only tests) start without a connection string.
        services.TryAddSingleton(_ => EwanConnectionString.FromConfiguration(configuration));
        services.TryAddSingleton<IEwanConnectionFactory, EwanConnectionFactory>();

        if (!services.Any(d => d.ServiceType == typeof(EwanDbContext)))
        {
            services.AddDbContext<EwanDbContext>((provider, options) => ConfigureEwanDbContext(
                options,
                provider.GetRequiredService<EwanConnectionString>(),
                provider.GetRequiredService<LaravelSessionInterceptor>()));
        }

        return services;
    }

    /// <summary>The one place the EF context is configured (also used by tests).</summary>
    public static DbContextOptionsBuilder ConfigureEwanDbContext(
        DbContextOptionsBuilder options,
        EwanConnectionString connectionString,
        LaravelSessionInterceptor interceptor)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(connectionString);
        return options
            .UseMySql(connectionString.Value, ServerVersion, mysql => mysql.UseNetTopologySuite())
            .AddInterceptors(interceptor);
    }
}
