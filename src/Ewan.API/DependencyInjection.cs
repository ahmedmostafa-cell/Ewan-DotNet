using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Ewan.API;

/// <summary>Service registration entry point for the API layer (spec FR-004).</summary>
public static class DependencyInjection
{
    public static IServiceCollection AddApi(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddHttpContextAccessor();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<Compat.Auth.LaravelAuth>();
        services.TryAddSingleton(Application.Authorization.DashboardPermissionCatalog.Default);
        services.TryAddScoped<Application.Authorization.DashboardGate>();
        return services;
    }
}
