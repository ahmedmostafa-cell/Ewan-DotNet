namespace Ewan.API;

/// <summary>Service registration entry point for the API layer (spec FR-004).</summary>
public static class DependencyInjection
{
    public static IServiceCollection AddApi(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services;
    }
}
