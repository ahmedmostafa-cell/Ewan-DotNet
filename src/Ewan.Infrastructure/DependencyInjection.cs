using Ewan.Application.Identity;
using Ewan.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StackExchange.Redis;

namespace Ewan.Infrastructure;

/// <summary>Service registration entry point for the Infrastructure layer (spec S-001 FR-004; R-04: new schema only).</summary>
public static class DependencyInjection
{
    /// <summary><c>ConnectionStrings:Ewan</c> — the application database.</summary>
    public const string ConnectionStringKey = "Ewan";

    /// <summary>The MySQL server line the model targets; fixed so startup needs no round-trip.</summary>
    public static readonly MySqlServerVersion ServerVersion = new(new Version(8, 0, 0));

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        // The schema (R-01): migrations-owned, utf8mb4. Resolved lazily: hosts without a database (/health-only tests) start.
        if (!services.Any(d => d.ServiceType == typeof(Data.AppDbContext)))
        {
            services.AddDbContext<Data.AppDbContext>((provider, options) => Data.AppDbContextFactory.Configure(
                options, configuration.GetConnectionString(ConnectionStringKey)
                    ?? throw new InvalidOperationException($"ConnectionStrings:{ConnectionStringKey} is not configured."))
                .AddInterceptors(new Data.TimestampInterceptor(provider.GetRequiredService<TimeProvider>())));
        }

        services.TryAddScoped<Application.Persistence.IAppDb>(provider => provider.GetRequiredService<Data.AppDbContext>());
        services.TryAddSingleton<Application.Persistence.IDbErrors, Data.MySqlDbErrors>();

        // Identity (design D10): settings from env; Redis connects on first use, so hosts without Redis start.
        var laravel = configuration.GetSection(LaravelIdentityOptions.Section);
        services.TryAddSingleton(new LaravelIdentityOptions
        {
            JwtSecret = laravel["JwtSecret"] ?? "",
            TrustedProxies = laravel["TrustedProxies"],
            JwtTtlMinutes = int.TryParse(laravel["JwtTtlMinutes"], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var ttl) && ttl > 0
                ? ttl : LaravelIdentityOptions.DefaultJwtTtlMinutes,
        });
        services.TryAddSingleton(new RedisKeys
        {
            Database = int.TryParse(configuration[RedisKeys.Section + ":Database"], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var db) ? db : 0,
        });
        services.TryAddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(
            configuration.GetConnectionString("Redis") ?? throw new InvalidOperationException("ConnectionStrings:Redis is not configured.")));
        services.TryAddSingleton<IRevocationStore, RedisRevocationStore>();
        services.TryAddScoped<IUserDirectory, UserDirectory>();
        services.TryAddScoped<Application.Authorization.IStaffDirectory, Authorization.StaffDirectory>();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<Application.RateLimiting.IRateLimitStore, RateLimiting.RedisRateLimitStore>();
        services.TryAddSingleton(new Application.RateLimiting.RateLimitOptions
        {
            AuthenticatedPerMinute = int.TryParse(laravel["AuthenticatedRateLimit"], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var perMinute) && perMinute > 0
                ? perMinute : Application.RateLimiting.RateLimitOptions.DefaultAuthenticatedPerMinute,
        });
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

        // Tap charge verification (Q-04, E1): on only when Tap:SecretKey is set (BA-04, the owner's key; never committed).
        var tap = configuration.GetSection(Payments.TapOptions.Section);
        var tapOptions = new Payments.TapOptions { SecretKey = tap["SecretKey"] ?? "" };
        if (Uri.TryCreate(tap["BaseUrl"], UriKind.Absolute, out var tapUrl))
        {
            tapOptions.BaseUrl = tapUrl;
        }

        if (!string.IsNullOrWhiteSpace(tap["Currency"]))
        {
            tapOptions.Currency = tap["Currency"]!;
        }

        if (int.TryParse(tap["TimeoutSeconds"], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var tapSeconds) && tapSeconds > 0)
        {
            tapOptions.Timeout = TimeSpan.FromSeconds(tapSeconds);
        }

        services.TryAddSingleton(tapOptions);
        services.AddHttpClient(Payments.TapOptions.HttpClientName);
        services.TryAddScoped<Application.Payments.ITapGateway, Payments.TapGateway>();

        // Tabby (F-06 decision 1): offered only when Tabby:SecretKey is set (BA-05, the owner's keys; never committed).
        var tabby = configuration.GetSection(Payments.TabbyOptions.Section);
        var tabbyOptions = new Payments.TabbyOptions
        {
            SecretKey = tabby["SecretKey"] ?? "",
            MerchantCode = tabby["MerchantCode"] ?? "",
            WebhookSecret = tabby["WebhookSecret"] ?? "",
        };
        if (Uri.TryCreate(tabby["BaseUrl"], UriKind.Absolute, out var tabbyUrl))
        {
            tabbyOptions.BaseUrl = tabbyUrl;
        }

        foreach (var (key, set) in new (string, Action<Uri>)[]
        {
            ("SuccessUrl", u => tabbyOptions.SuccessUrl = u), ("CancelUrl", u => tabbyOptions.CancelUrl = u), ("FailureUrl", u => tabbyOptions.FailureUrl = u),
        })
        {
            if (Uri.TryCreate(tabby[key], UriKind.Absolute, out var url))
            {
                set(url);
            }
        }

        if (!string.IsNullOrWhiteSpace(tabby["Currency"]))
        {
            tabbyOptions.Currency = tabby["Currency"]!;
        }

        if (!string.IsNullOrWhiteSpace(tabby["WebhookHeader"]))
        {
            tabbyOptions.WebhookHeader = tabby["WebhookHeader"]!;
        }

        if (int.TryParse(tabby["TimeoutSeconds"], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var tabbySeconds) && tabbySeconds > 0)
        {
            tabbyOptions.Timeout = TimeSpan.FromSeconds(tabbySeconds);
        }

        services.TryAddSingleton(tabbyOptions);
        services.AddHttpClient(Payments.TabbyOptions.HttpClientName);
        services.AddScoped<Application.Payments.IInstallmentGateway, Payments.TabbyGateway>();

        // Tamara (F-07 decision 1): offered only when Tamara:ApiToken is set (BA-06, the owner's keys; never committed).
        var tamara = configuration.GetSection(Payments.TamaraOptions.Section);
        var tamaraOptions = new Payments.TamaraOptions { ApiToken = tamara["ApiToken"] ?? "", NotificationKey = tamara["NotificationKey"] ?? "" };
        foreach (var (key, set) in new (string, Action<Uri>)[]
        {
            ("BaseUrl", u => tamaraOptions.BaseUrl = u), ("SuccessUrl", u => tamaraOptions.SuccessUrl = u), ("CancelUrl", u => tamaraOptions.CancelUrl = u),
            ("FailureUrl", u => tamaraOptions.FailureUrl = u), ("NotificationUrl", u => tamaraOptions.NotificationUrl = u),
        })
        {
            if (Uri.TryCreate(tamara[key], UriKind.Absolute, out var url))
            {
                set(url);
            }
        }

        if (!string.IsNullOrWhiteSpace(tamara["Currency"]))
        {
            tamaraOptions.Currency = tamara["Currency"]!;
        }

        if (!string.IsNullOrWhiteSpace(tamara["CountryCode"]))
        {
            tamaraOptions.CountryCode = tamara["CountryCode"]!;
        }

        if (int.TryParse(tamara["Instalments"], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var instalments) && instalments > 0)
        {
            tamaraOptions.Instalments = instalments;
        }

        if (int.TryParse(tamara["TimeoutSeconds"], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var tamaraSeconds) && tamaraSeconds > 0)
        {
            tamaraOptions.Timeout = TimeSpan.FromSeconds(tamaraSeconds);
        }

        services.TryAddSingleton(tamaraOptions);
        services.AddHttpClient(Payments.TamaraOptions.HttpClientName);
        services.AddScoped<Application.Payments.IInstallmentGateway, Payments.TamaraGateway>();

        // The refund worker's pace, shared by the instalment gateways (F-06 decision 7).
        var installments = new Payments.InstallmentOptions();
        if (int.TryParse(configuration[Payments.InstallmentOptions.Section + ":RefundIntervalSeconds"], System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var refundSeconds))
        {
            installments.RefundInterval = TimeSpan.FromSeconds(refundSeconds);
        }

        services.TryAddSingleton(installments);

        return services;
    }
}
