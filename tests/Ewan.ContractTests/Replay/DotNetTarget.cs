using Ewan.API;
using Ewan.Domain.Model;
using Ewan.Golden;
using Ewan.Golden.Model;
using Ewan.Infrastructure.Data;
using Ewan.Infrastructure.Seeding;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;
using Testcontainers.MySql;
using Testcontainers.Redis;

namespace Ewan.ContractTests.Replay;

/// <summary>
/// The .NET side of a replay (spec S-003 FR-007, R-04 FR-005): the API hosted in-process against a disposable MySQL with
/// the new schema (migrations) and a disposable Redis, with the same fixed values the recorder gave Laravel. Seed names
/// resolve for the new schema: <c>minimal</c> = the legacy minimal seed's two countries (same ids, codes, translations and
/// times; S-016 clarification 5); <c>full</c> = the R-02 simulation (small, seed 42).
/// </summary>
public sealed class DotNetTarget : IScenarioTarget, IAsyncLifetime
{
    public static readonly SeedOptions FullSeed = SeedOptions.For(SeedScale.Small, 42);

    private readonly MySqlContainer _mysql = new MySqlBuilder(RecordingEnvironment.MySqlImage)
        .WithCommand("--default-authentication-plugin=mysql_native_password")
        .WithUsername("root")
        .Build();

    private readonly RedisContainer _redis = new RedisBuilder(RecordingEnvironment.RedisImage).Build();
    private readonly SideEffectCapture _capture = new();
    private WebApplicationFactory<ApiAssemblyMarker> _factory = null!;
    private ConnectionMultiplexer _redisClient = null!;

    public HttpClient Http { get; private set; } = null!;

    public string ConnectionString => _mysql.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_mysql.StartAsync(), _redis.StartAsync()).ConfigureAwait(false);
        _redisClient = await ConnectionMultiplexer.ConnectAsync(_redis.GetConnectionString() + ",allowAdmin=true").ConfigureAwait(false);
        _factory = new WebApplicationFactory<ApiAssemblyMarker>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Ewan", ConnectionString);
            builder.UseSetting("ConnectionStrings:Redis", _redis.GetConnectionString());
            builder.UseSetting("Laravel:AppUrl", RecordingEnvironment.AppUrl);
            builder.UseSetting("Laravel:JwtSecret", RecordingEnvironment.JwtSecret);

            // The {{jwt:N}} fixture tokens are Laravel-era tokens (no exp) issued on the recording date; Q-05 (E7) expires such
            // tokens one lifetime after iat. Their age is not under replay (StaffAuthFixesTests covers it): ten years.
            builder.UseSetting("Laravel:JwtTtlMinutes", "5256000");

            // E-01: the recordings carry Laravel's X-RateLimit-Limit 60 on every step, also for signed-in users.
            builder.UseSetting("Laravel:AuthenticatedRateLimit", "60");
            builder.UseSetting("Laravel:SmsApiUrl", RecordingEnvironment.SmsApiUrl);
            builder.UseSetting("Laravel:SmsToken", RecordingEnvironment.SmsToken);
            builder.UseSetting("Laravel:FirebaseCredentials", SideEffectCapture.FakeFirebaseCredentials());
            builder.ConfigureTestServices(services => services
                .AddHttpClient(Ewan.Infrastructure.SideEffects.LaravelServicesOptions.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(_capture.CreateHandler));
        });
        Http = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    }

    public async Task ResetAsync(string seed, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(seed);
        switch (seed)
        {
            case "minimal":
                await using (var db = CreateContext())
                {
                    await db.Database.EnsureDeletedAsync(cancellationToken).ConfigureAwait(false);
                    await db.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
                    db.Countries.AddRange(MinimalCountries());
                    await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                }

                break;
            case "full":
                await SimulationSeeder.ResetAndSeedAsync(ConnectionString, FullSeed, cancellationToken).ConfigureAwait(false);
                break;
            case "full+shipping-city":
                await SimulationSeeder.ResetAndSeedAsync(ConnectionString, FullSeed, cancellationToken).ConfigureAwait(false);
                await using (var db = CreateContext())
                {
                    await db.Settings.Where(x => x.Key == "shipping_on").ExecuteUpdateAsync(u => u.SetProperty(x => x.Value, "city"), cancellationToken).ConfigureAwait(false);
                }

                break;
            case "full+checkout" or "full+checkout+media":
                // Seeds/overlays/checkout.sql on top of the Laravel baseline's checkout settings, which the new seed does not share.
                await SimulationSeeder.ResetAndSeedAsync(ConnectionString, FullSeed, cancellationToken).ConfigureAwait(false);
                await using (var db = CreateContext())
                {
                    foreach (var (key, value) in new[]
                    {
                        ("min_provider_wallet", "-1"), ("shipping_on", "distance"), ("shipping_price", "20"), ("total_product_for_discount_shipping", "500"),
                        ("app_percentage", "15"), ("vat_percentage", "15"),
                    })
                    {
                        if (await db.Settings.Where(x => x.Key == key).ExecuteUpdateAsync(u => u.SetProperty(x => x.Value, value), cancellationToken).ConfigureAwait(false) == 0)
                        {
                            db.Settings.Add(new Setting { Key = key, Value = value, Type = "number" });
                        }
                    }

                    await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                    if (seed.EndsWith("+media", StringComparison.Ordinal))
                    {
                        // Seeds/overlays/media.sql: every new product gets one product-level image.
                        await db.Database.ExecuteSqlRawAsync(
                            "CREATE TRIGGER golden_product_media AFTER INSERT ON products FOR EACH ROW INSERT INTO product_images (product_id, `option`, file, sort, created_at, updated_at) " +
                            "VALUES (NEW.id, 'product', 'golden.png', 0, UTC_TIMESTAMP(), UTC_TIMESTAMP())", cancellationToken).ConfigureAwait(false);
                    }
                }

                break;
            default:
                // Laravel's setting overlays (full+sms-on, …) get a new-schema equivalent in the Phase P story that needs one.
                throw new NotSupportedException($"seed '{seed}' has no new-schema equivalent yet");
        }

        await _redisClient.GetServers()[0].FlushAllDatabasesAsync().ConfigureAwait(false);
    }

    /// <summary>Seeds/minimal.sql on the new schema (Laravel stored Asia/Riyadh wall time; the new schema stores UTC).</summary>
    private static IEnumerable<Country> MinimalCountries()
    {
        static Country Make(long id, string code, string shortName, string continent, DateTime riyadh, (string Name, string Slug, string Currency, string Nationality) ar, (string Name, string Slug, string Currency, string Nationality) en)
        {
            var utc = DateTime.SpecifyKind(riyadh.AddHours(-3), DateTimeKind.Utc);
            var country = new Country { Id = id, PhoneCode = code, ShortName = shortName, ShowPhoneCode = "+" + code, Continent = continent, CreatedAt = utc, UpdatedAt = utc };
            foreach (var (locale, t) in new[] { ("ar", ar), ("en", en) })
            {
                country.Translations.Add(new CountryTranslation { Locale = locale, Name = t.Name, Slug = t.Slug, Currency = t.Currency, Nationality = t.Nationality });
            }

            return country;
        }

        yield return Make(1, "966", "SA", "asia", new DateTime(2025, 1, 1, 10, 0, 0), ("السعودية", "saudi", "ريال", "سعودي"), ("Saudi Arabia", "saudi", "SAR", "Saudi"));
        yield return Make(2, "20", "EG", "africa", new DateTime(2025, 1, 2, 10, 0, 0), ("مصر", "egypt", "جنيه", "مصري"), ("Egypt", "egypt", "EGP", "Egyptian"));
    }

    /// <summary>A context on the replay database (tests arrange extra rows with it).</summary>
    public AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>();
        AppDbContextFactory.Configure(options, ConnectionString).AddInterceptors(new TimestampInterceptor(TimeProvider.System));
        return new AppDbContext(options.Options);
    }

    /// <summary>Push/SMS calls the API made since the last drain (S-012).</summary>
    public Task<IReadOnlyList<SideEffect>> DrainSideEffectsAsync(CancellationToken cancellationToken) =>
        Task.FromResult(_capture.Drain());

    /// <summary>The API's services (contract tests drive side-effect services directly).</summary>
    public IServiceProvider Services => _factory.Services;

    public async ValueTask DisposeAsync()
    {
        Http?.Dispose();
        _redisClient?.Dispose();
        if (_factory is not null)
        {
            await _factory.DisposeAsync().ConfigureAwait(false);
        }

        await _redis.DisposeAsync().ConfigureAwait(false);
        await _mysql.DisposeAsync().ConfigureAwait(false);
    }
}
