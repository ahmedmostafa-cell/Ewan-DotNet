using FluentValidation;
using Mediator;
using Microsoft.Extensions.DependencyInjection;

namespace Ewan.Application;

/// <summary>Service registration entry point for the Application layer (spec FR-004, design D22).</summary>
public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (services.Any(d => d.ServiceType == typeof(IMediator)))
        {
            return services;
        }

        services.AddMediator(options => options.ServiceLifetime = ServiceLifetime.Scoped);
        services.AddScoped<Localization.RequestLocale>();
        services.AddScoped<RateLimiting.LaravelRateLimiter>();
        services.AddScoped<Storage.LaravelUploads>();
        services.AddScoped<Payments.TapVerifier>();
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly, includeInternalTypes: true);
        return services;
    }
}
