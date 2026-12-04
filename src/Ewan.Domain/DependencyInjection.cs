using Microsoft.Extensions.DependencyInjection;

namespace Ewan.Domain;

/// <summary>Service registration entry point for the Domain layer (spec FR-004).</summary>
public static class DependencyInjection
{
    public static IServiceCollection AddDomain(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services;
    }
}
