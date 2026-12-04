using Ewan.Application.RateLimiting;
using Ewan.Infrastructure.Identity;
using StackExchange.Redis;

namespace Ewan.Infrastructure.RateLimiting;

/// <summary>
/// Laravel's RedisStore operations behind <c>Illuminate\Cache\RateLimiter</c> (design D26, §5.4): numeric values raw,
/// <c>add</c> = set-if-absent with expiry, <c>increment</c> = INCRBY; keys in the cache database with Laravel's prefixes.
/// </summary>
public sealed class RedisRateLimitStore(IConnectionMultiplexer redis, LaravelRedisOptions options, TimeProvider clock) : IRateLimitStore
{
    public async Task<long> AttemptsAsync(string key, CancellationToken cancellationToken)
    {
        var value = await Db.StringGetAsync(options.CacheKey(key)).ConfigureAwait(false);
        return value.IsNull ? 0 : (long)value;
    }

    public async Task<bool> TooManyAttemptsAsync(string key, int maxAttempts, CancellationToken cancellationToken)
    {
        if (await AttemptsAsync(key, cancellationToken).ConfigureAwait(false) < maxAttempts)
        {
            return false;
        }

        if (await Db.KeyExistsAsync(options.CacheKey(key + ":timer")).ConfigureAwait(false))
        {
            return true;
        }

        await Db.KeyDeleteAsync(options.CacheKey(key)).ConfigureAwait(false);
        return false;
    }

    public async Task<long> HitAsync(string key, int decaySeconds, CancellationToken cancellationToken)
    {
        var decay = TimeSpan.FromSeconds(decaySeconds);
        var availableAt = clock.GetUtcNow().ToUnixTimeSeconds() + decaySeconds;
        await Db.StringSetAsync(options.CacheKey(key + ":timer"), availableAt, decay, When.NotExists).ConfigureAwait(false);
        var added = await Db.StringSetAsync(options.CacheKey(key), 0, decay, When.NotExists).ConfigureAwait(false);
        var hits = await Db.StringIncrementAsync(options.CacheKey(key)).ConfigureAwait(false);
        if (!added && hits == 1)
        {
            await Db.StringSetAsync(options.CacheKey(key), 1, decay).ConfigureAwait(false);
        }

        return hits;
    }

    private IDatabase Db => redis.GetDatabase(options.CacheDatabase);
}
