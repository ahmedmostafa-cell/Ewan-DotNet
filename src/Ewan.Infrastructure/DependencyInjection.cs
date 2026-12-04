using Ewan.Application.Identity;
using Ewan.Application.Persistence;
using Ewan.Infrastructure.Identity;
using Ewan.Infrastructure.Persistence;
using Ewan.Infrastructure.Persistence.Connection;
using Ewan.Infrastructure.Persistence.Session;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StackExchange.Redis;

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

        // The new schema (R-01): migrations-owned, utf8mb4, raw connection string (no legacy Laravel options).
        if (!services.Any(d => d.ServiceType == typeof(Data.AppDbContext)))
        {
            services.AddDbContext<Data.AppDbContext>((provider, options) => Data.AppDbContextFactory.Configure(
                options, configuration.GetConnectionString(EwanConnectionString.ConfigurationKey)
                    ?? throw new InvalidOperationException($"ConnectionStrings:{EwanConnectionString.ConfigurationKey} is not configured."))
                .AddInterceptors(new Data.TimestampInterceptor(provider.GetRequiredService<TimeProvider>())));
        }

        // Identity (design D10/D11): settings from env; Redis connects on first use, so hosts without Redis start.
        var laravel = configuration.GetSection(LaravelRedisOptions.Section);
        services.TryAddSingleton(new LaravelIdentityOptions { JwtSecret = laravel["JwtSecret"] ?? "", TrustedProxies = laravel["TrustedProxies"] });
        services.TryAddSingleton(new LaravelRedisOptions
        {
            RedisPrefix = laravel["RedisPrefix"] ?? "",
            CachePrefix = laravel["CachePrefix"] ?? "",
            CacheDatabase = int.TryParse(laravel["CacheDatabase"], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var db) ? db : 1,
        });
        services.TryAddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(
            configuration.GetConnectionString("Redis") ?? throw new InvalidOperationException("ConnectionStrings:Redis is not configured.")));
        services.TryAddSingleton<IRevocationStore, RedisRevocationStore>();
        services.TryAddScoped<IUserDirectory, UserDirectory>();
        services.TryAddScoped<Application.Authorization.IStaffDirectory, Authorization.StaffDirectory>();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<Application.RateLimiting.IRateLimitStore, RateLimiting.RedisRateLimitStore>();
        services.TryAddSingleton(new Storage.LaravelStorageOptions
        {
            Root = laravel["StorageRoot"] ?? "",
            Driver = laravel["FilesystemDriver"] ?? "local",
            AppUrl = laravel["AppUrl"] ?? "",
            AssetUrl = laravel["AssetUrl"],
        });
        services.TryAddSingleton<Application.Storage.IPublicDisk, Storage.LocalPublicDisk>();
        services.TryAddSingleton<Application.Storage.IImageReencoder, Storage.SkiaImageReencoder>();

        // Side effects (S-012): FCM, OurSMS, settings, database notifications.
        services.TryAddSingleton(new SideEffects.LaravelServicesOptions
        {
            FirebaseCredentials = laravel["FirebaseCredentials"] ?? "",
            SmsApiUrl = laravel["SmsApiUrl"] ?? "https://api.oursms.com/api-a/msgs",
            SmsToken = laravel["SmsToken"] ?? "",
            SmsSource = laravel["SmsSource"] ?? "Ewan-Q",
        });
        services.AddHttpClient(SideEffects.LaravelServicesOptions.HttpClientName);
        services.TryAddScoped<Application.SideEffects.IPushNotifier, SideEffects.FcmPushNotifier>();
        services.TryAddScoped<Application.SideEffects.ISmsSender, SideEffects.OurSmsSender>();
        services.TryAddScoped<Application.SideEffects.ISettings, SideEffects.LaravelSettings>();
        services.TryAddScoped<Application.SideEffects.INotificationWriter, SideEffects.NotificationWriter>();
        services.TryAddScoped<Application.Writes.ILaravelWrites, Writes.LaravelWrites>();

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
