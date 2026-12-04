using System.Text.Json.Nodes;
using Ewan.Golden;
using Ewan.Infrastructure.Identity;
using StackExchange.Redis;
using Testcontainers.Redis;

namespace Ewan.ContractTests.Identity;

/// <summary>
/// Spec S-009 / design D11, §5.4: the revocation store reads and writes exactly the Redis bytes Laravel's compat
/// storage does (key layout and value recorded by the real container-replacement run in
/// revocation-protocol.evidence.json).
/// </summary>
[Trait("Category", "S009")]
public sealed class RevocationContractTests : IAsyncLifetime
{
    private static readonly LaravelRedisOptions LaravelDefaults = new() { RedisPrefix = "laravel_database_", CachePrefix = "laravel_cache", CacheDatabase = 1 };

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
    public void Container_replacement_run_passed_and_recorded_the_shared_key_layout()
    {
        var evidence = JsonNode.Parse(File.ReadAllText(Replay.Paths.Contract("Identity", "revocation-protocol.evidence.json")))!;
        var store = new RedisRevocationStore(_connection, LaravelDefaults);

        ((int)evidence["failures"]!).Should().Be(0);
        evidence["checks"]!.AsArray().Should().HaveCountGreaterThanOrEqualTo(16).And.OnlyContain(c => (bool)c!["pass"]!);
        evidence["redisKeysDb1"]!.AsArray().Select(k => (string)k!).Should().Equal(store.LegacyKey, store.RevokedKey("{jti}"));
        ((string)evidence["laravelRef"]!).Should().StartWith("origin/release@");
    }

    [Fact]
    public async Task Revocations_are_written_as_laravel_writes_them()
    {
        var ct = TestContext.Current.CancellationToken;
        var store = new RedisRevocationStore(_connection, LaravelDefaults);
        var db = _connection.GetDatabase(1);

        await store.RevokeAsync("jti-written-by-dotnet", ct);

        ((string?)await db.StringGetAsync("laravel_database_laravel_cache:ewan:jwt:revoked:jti-written-by-dotnet")).Should().Be("s:7:\"forever\";");
        (await db.KeyTimeToLiveAsync("laravel_database_laravel_cache:ewan:jwt:revoked:jti-written-by-dotnet")).Should().BeNull("revocations never expire");
    }

    [Fact]
    public async Task Revocations_written_by_laravel_and_the_export_are_honoured()
    {
        var ct = TestContext.Current.CancellationToken;
        var store = new RedisRevocationStore(_connection, LaravelDefaults);
        var db = _connection.GetDatabase(1);
        await db.StringSetAsync("laravel_database_laravel_cache:ewan:jwt:revoked:by-laravel", "s:7:\"forever\";");
        await db.StringSetAsync("laravel_database_laravel_cache:ewan:jwt:revoked:other-value", "i:1;");
        await db.SetAddAsync("laravel_database_laravel_cache:ewan:jwt:legacy-sha1", RedisRevocationStore.LegacyMember("exported"));

        (await store.IsRevokedAsync("by-laravel", ct)).Should().BeTrue();
        (await store.IsRevokedAsync("exported", ct)).Should().BeTrue();
        (await store.IsRevokedAsync("other-value", ct)).Should().BeFalse("tymon only treats 'forever' as revoked without exp");
        (await store.IsRevokedAsync("never-revoked", ct)).Should().BeFalse();
        RedisRevocationStore.LegacyMember("abc").Should().Be("a9993e364706816aba3e25717850c26c9cd0d89d", "sha1, as the file cache names entries");
    }

    [Fact]
    public async Task Key_layout_follows_laravels_prefix_rules()
    {
        new LaravelRedisOptions { RedisPrefix = "p_", CachePrefix = "" }.CacheKey("k").Should().Be("p_k", "an empty cache prefix adds no colon");
        new LaravelRedisOptions { RedisPrefix = "", CachePrefix = "c" }.CacheKey("k").Should().Be("c:k");
        await FluentActions.Invoking(() => new RedisRevocationStore(_connection, LaravelDefaults).IsRevokedAsync(null!, CancellationToken.None)).Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Invoking(() => new RedisRevocationStore(_connection, LaravelDefaults).RevokeAsync(null!, CancellationToken.None)).Should().ThrowAsync<ArgumentNullException>();
    }
}
