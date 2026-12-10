using Ewan.Application.Identity;
using StackExchange.Redis;

namespace Ewan.Infrastructure.Identity;

/// <summary>Ewan's own Redis keys (R-04; rev 4 retired the formats shared with Laravel): one database, an <c>ewan:</c> prefix.</summary>
public sealed class RedisKeys
{
    public const string Section = "Redis";

    /// <summary><c>Redis:Database</c> (default 0).</summary>
    public int Database { get; init; }

    public static string Revoked(string jti) => "ewan:jwt:revoked:" + jti;

    public static string Throttle(string key) => "ewan:throttle:" + key;
}

/// <summary>A revocation is the key <c>ewan:jwt:revoked:{jti}</c> (value 1), expiring when the token does (Q-05, E7).</summary>
public sealed class RedisRevocationStore(IConnectionMultiplexer redis, RedisKeys keys) : IRevocationStore
{
    public Task<bool> IsRevokedAsync(string jti, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(jti);
        return redis.GetDatabase(keys.Database).KeyExistsAsync(RedisKeys.Revoked(jti));
    }

    public Task RevokeAsync(string jti, DateTimeOffset? until, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(jti);
        var database = redis.GetDatabase(keys.Database);
        if (until is not { } end)
        {
            return database.StringSetAsync(RedisKeys.Revoked(jti), 1);
        }

        var left = end - DateTimeOffset.UtcNow;
        return database.StringSetAsync(RedisKeys.Revoked(jti), 1, left > TimeSpan.Zero ? left : TimeSpan.FromSeconds(1));
    }
}
