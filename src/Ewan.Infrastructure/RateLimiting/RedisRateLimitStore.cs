using Ewan.Application.RateLimiting;
using Ewan.Infrastructure.Identity;
using StackExchange.Redis;

namespace Ewan.Infrastructure.RateLimiting;

/// <summary>
/// The operations behind Laravel's <c>Illuminate\Cache\RateLimiter</c> on Redis: <c>add</c> = set-if-absent with expiry,
/// <c>increment</c> = INCRBY; keys <c>ewan:throttle:{key}</c> and <c>…:timer</c> (R-04: Ewan's own keys).
/// </summary>
public sealed class RedisRateLimitStore(IConnectionMultiplexer redis, RedisKeys keys, TimeProvider clock) : IRateLimitStore
{
    public async Task<long> AttemptsAsync(string key, CancellationToken cancellationToken)
    {
        var value = await Db.StringGetAsync(RedisKeys.Throttle(key)).ConfigureAwait(false);
        return value.IsNull ? 0 : (long)value;
    }

    public async Task<bool> TooManyAttemptsAsync(string key, int maxAttempts, CancellationToken cancellationToken)
    {
        if (await AttemptsAsync(key, cancellationToken).ConfigureAwait(false) < maxAttempts)
        {
            return false;
        }

        if (await Db.KeyExistsAsync(RedisKeys.Throttle(key + ":timer")).ConfigureAwait(false))
        {
            return true;
        }

        await Db.KeyDeleteAsync(RedisKeys.Throttle(key)).ConfigureAwait(false);
        return false;
    }

    public async Task<long> HitAsync(string key, int decaySeconds, CancellationToken cancellationToken)
    {
        var decay = TimeSpan.FromSeconds(decaySeconds);
        var availableAt = clock.GetUtcNow().ToUnixTimeSeconds() + decaySeconds;
        await Db.StringSetAsync(RedisKeys.Throttle(key + ":timer"), availableAt, decay, When.NotExists).ConfigureAwait(false);
        var added = await Db.StringSetAsync(RedisKeys.Throttle(key), 0, decay, When.NotExists).ConfigureAwait(false);
        var hits = await Db.StringIncrementAsync(RedisKeys.Throttle(key)).ConfigureAwait(false);
        if (!added && hits == 1)
        {
            await Db.StringSetAsync(RedisKeys.Throttle(key), 1, decay).ConfigureAwait(false);
        }

        return hits;
    }

    private IDatabase Db => redis.GetDatabase(keys.Database);
}
