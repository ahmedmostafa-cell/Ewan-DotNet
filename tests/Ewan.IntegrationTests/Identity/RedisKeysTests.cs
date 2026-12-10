using Ewan.Infrastructure.Identity;
using Ewan.Infrastructure.RateLimiting;
using Ewan.IntegrationTests.Infrastructure;
using StackExchange.Redis;
using Testcontainers.Redis;

namespace Ewan.IntegrationTests.Identity;

/// <summary>R-04 US2: revocations and limiter counters live under Ewan's own keys in the configured database.</summary>
[Trait("Category", "R04")]
public sealed class RedisKeysTests : IAsyncLifetime
{
    private readonly RedisContainer _redis = new RedisBuilder("redis:7-alpine").Build();
    private ConnectionMultiplexer _client = null!;

    public async ValueTask InitializeAsync()
    {
        await DockerRequirement.StartAsync(() => _redis.StartAsync());
        _client = await ConnectionMultiplexer.ConnectAsync(_redis.GetConnectionString() + ",allowAdmin=true");
    }

    public async ValueTask DisposeAsync()
    {
        _client?.Dispose();
        await _redis.DisposeAsync();
    }

    [Fact]
    public async Task Revocation_and_throttle_write_only_ewan_keys()
    {
        var ct = TestContext.Current.CancellationToken;
        var keys = new RedisKeys { Database = 2 };
        var revocations = new RedisRevocationStore(_client, keys);
        var limiter = new RedisRateLimitStore(_client, keys, TimeProvider.System);

        (await revocations.IsRevokedAsync("jti-1", ct)).Should().BeFalse();
        await revocations.RevokeAsync("jti-1", null, ct);
        (await revocations.IsRevokedAsync("jti-1", ct)).Should().BeTrue();
        (await limiter.HitAsync("k", 60, ct)).Should().Be(1);
        (await limiter.AttemptsAsync("k", ct)).Should().Be(1);

        var server = _client.GetServers()[0];
        server.Keys(2).Select(k => k.ToString()).Should().BeEquivalentTo(["ewan:jwt:revoked:jti-1", "ewan:throttle:k", "ewan:throttle:k:timer"]);
        server.Keys(0).Should().BeEmpty("only the configured database is used");
        (await _client.GetDatabase(2).KeyTimeToLiveAsync("ewan:jwt:revoked:jti-1")).Should().BeNull("revocations never expire");
    }
}
