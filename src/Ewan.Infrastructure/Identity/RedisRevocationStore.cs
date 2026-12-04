using System.Security.Cryptography;
using System.Text;
using Ewan.Application.Identity;
using StackExchange.Redis;

namespace Ewan.Infrastructure.Identity;

/// <summary>Laravel's Redis naming (design §5.4): <c>REDIS_PREFIX</c> client prefix, <c>CACHE_PREFIX</c> store prefix, cache DB.</summary>
public sealed class LaravelRedisOptions
{
    public const string Section = "Laravel";

    /// <summary><c>REDIS_PREFIX</c> (Laravel default <c>slug(APP_NAME)_database_</c>).</summary>
    public string RedisPrefix { get; set; } = "";

    /// <summary><c>CACHE_PREFIX</c> (Laravel default <c>slug(APP_NAME)_cache</c>).</summary>
    public string CachePrefix { get; set; } = "";

    /// <summary><c>REDIS_CACHE_DB</c> (Laravel default 1).</summary>
    public int CacheDatabase { get; set; } = 1;

    /// <summary>A cache key as Laravel's RedisStore writes it: client prefix + store prefix + <c>:</c> + key.</summary>
    public string CacheKey(string key) => RedisPrefix + (CachePrefix.Length > 0 ? CachePrefix + ":" : "") + key;
}

/// <summary>
/// Design D11 / §5.4, shared with Laravel's compatibility blacklist storage (laravel-compat/): a revocation is the
/// cache entry <c>ewan:jwt:revoked:{jti}</c> holding PHP-serialized <c>forever</c>; legacy file revocations are
/// <c>sha1(jti)</c> members of <c>ewan:jwt:legacy-sha1</c> (written by the export script).
/// </summary>
public sealed class RedisRevocationStore(IConnectionMultiplexer redis, LaravelRedisOptions options) : IRevocationStore
{
    /// <summary>Laravel RedisStore value for <c>Cache::forever($key, 'forever')</c> (PHP <c>serialize('forever')</c>).</summary>
    public const string ForeverValue = "s:7:\"forever\";";

    public string RevokedKey(string jti) => options.CacheKey("ewan:jwt:revoked:" + jti);

    public string LegacyKey => options.CacheKey("ewan:jwt:legacy-sha1");

    public async Task<bool> IsRevokedAsync(string jti, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(jti);
        var db = redis.GetDatabase(options.CacheDatabase);
        return await db.StringGetAsync(RevokedKey(jti)).ConfigureAwait(false) == ForeverValue
            || await db.SetContainsAsync(LegacyKey, LegacyMember(jti)).ConfigureAwait(false);
    }

    public Task RevokeAsync(string jti, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(jti);
        return redis.GetDatabase(options.CacheDatabase).StringSetAsync(RevokedKey(jti), ForeverValue);
    }

    /// <summary>The file cache names each entry <c>sha1(key)</c>; the export script copies those names into the set.</summary>
#pragma warning disable CA5350 // Laravel compatibility: FileStore's file name, an identifier, not a security control.
    public static string LegacyMember(string jti) => Convert.ToHexStringLower(SHA1.HashData(Encoding.UTF8.GetBytes(jti)));
#pragma warning restore CA5350
}
