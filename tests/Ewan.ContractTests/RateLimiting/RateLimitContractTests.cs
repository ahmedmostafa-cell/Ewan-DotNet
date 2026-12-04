using System.Text.Json.Nodes;
using Ewan.Application.RateLimiting;
using Ewan.Golden;
using Ewan.Infrastructure.Identity;
using Ewan.Infrastructure.RateLimiting;
using StackExchange.Redis;
using Testcontainers.Redis;

namespace Ewan.ContractTests.RateLimiting;

/// <summary>
/// Spec S-010 / design D26, §5.4: the Redis limiter performs Laravel's cache operations on Laravel's keys (layout and
/// shared counting recorded by the alternating-runtime run in rate-limit-protocol.evidence.json).
/// </summary>
[Trait("Category", "S010")]
public sealed class RateLimitContractTests : IAsyncLifetime
{
    private static readonly LaravelRedisOptions LaravelDefaults = new() { RedisPrefix = "laravel_database_", CachePrefix = "laravel_cache", CacheDatabase = 1 };
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_764_851_400);

    private readonly RedisContainer _redis = new RedisBuilder(RecordingEnvironment.RedisImage).Build();
    private ConnectionMultiplexer _connection = null!;

    public async ValueTask InitializeAsync()
    {
        await _redis.StartAsync(TestContext.Current.CancellationToken);
        _connection = await ConnectionMultiplexer.ConnectAsync(_redis.GetConnectionString());
    }

    public async ValueTask DisposeAsync()
    {
        await _connection.DisposeAsync();
        await _redis.DisposeAsync();
    }

    [Fact]
    public void Alternating_runtime_run_passed_on_the_shared_counter()
    {
        var evidence = JsonNode.Parse(File.ReadAllText(Replay.Paths.Contract("RateLimiting", "rate-limit-protocol.evidence.json")))!;

        ((int)evidence["failures"]!).Should().Be(0);
        evidence["checks"]!.AsArray().Should().HaveCountGreaterThanOrEqualTo(10).And.OnlyContain(c => (bool)c!["pass"]!);
        ((string)evidence["userCounterKey"]!).Should().Be(LaravelDefaults.CacheKey(LaravelRateLimiter.Key("3")));
    }

    [Fact]
    public async Task Hits_write_laravels_counter_and_timer()
    {
        var ct = TestContext.Current.CancellationToken;
        var store = Store();
        var db = _connection.GetDatabase(1);
        var key = LaravelDefaults.CacheKey("k1");

        (await store.HitAsync("k1", 60, ct)).Should().Be(1);
        (await store.HitAsync("k1", 60, ct)).Should().Be(2);

        ((string?)await db.StringGetAsync(key)).Should().Be("2");
        ((string?)await db.StringGetAsync(key + ":timer")).Should().Be("1764851460");
        (await db.KeyTimeToLiveAsync(key))!.Value.TotalSeconds.Should().BeInRange(1, 60);
        (await store.AttemptsAsync("k1", ct)).Should().Be(2);
        (await store.AttemptsAsync("absent", ct)).Should().Be(0);
    }

    [Fact]
    public async Task Too_many_needs_a_live_timer_and_a_stale_counter_is_reset()
    {
        var ct = TestContext.Current.CancellationToken;
        var store = Store();
        var db = _connection.GetDatabase(1);
        await db.StringSetAsync(LaravelDefaults.CacheKey("full"), 60);
        await db.StringSetAsync(LaravelDefaults.CacheKey("full:timer"), 1764851460);
        await db.StringSetAsync(LaravelDefaults.CacheKey("stale"), 60);

        (await store.TooManyAttemptsAsync("full", 60, ct)).Should().BeTrue();
        (await store.TooManyAttemptsAsync("stale", 60, ct)).Should().BeFalse();
        (await db.KeyExistsAsync(LaravelDefaults.CacheKey("stale"))).Should().BeFalse("Laravel resets a counter whose timer expired");
        (await store.TooManyAttemptsAsync("under", 60, ct)).Should().BeFalse();
    }

    [Fact]
    public async Task A_counter_without_expiry_is_repaired_on_its_first_hit()
    {
        var ct = TestContext.Current.CancellationToken;
        var db = _connection.GetDatabase(1);
        await db.StringSetAsync(LaravelDefaults.CacheKey("orphan"), 0);

        (await Store().HitAsync("orphan", 60, ct)).Should().Be(1);

        (await db.KeyTimeToLiveAsync(LaravelDefaults.CacheKey("orphan"))).Should().NotBeNull("put($key, 1, $decay) restores the expiry");
    }

    private RedisRateLimitStore Store() => new(_connection, LaravelDefaults, new FixedTime());

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
