using Ewan.Infrastructure.Persistence.Session;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Ewan.Infrastructure;

/// <summary>Service registration entry point for the Infrastructure layer (spec FR-004).</summary>
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.TryAddSingleton<LaravelSessionInterceptor>();
        return services;
    }
}
