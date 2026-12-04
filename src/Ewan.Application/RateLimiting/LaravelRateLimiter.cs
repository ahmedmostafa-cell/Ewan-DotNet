using System.Security.Cryptography;
using System.Text;

namespace Ewan.Application.RateLimiting;

/// <summary>Laravel's cache-backed limiter primitives (<c>Illuminate\Cache\RateLimiter</c>) over the shared store.</summary>
public interface IRateLimitStore
{
    /// <summary><c>attempts($key)</c>: the counter, 0 when absent.</summary>
    Task<long> AttemptsAsync(string key, CancellationToken cancellationToken);

    /// <summary><c>tooManyAttempts</c>: at/over the limit with a live <c>:timer</c>; a stale counter is reset.</summary>
    Task<bool> TooManyAttemptsAsync(string key, int maxAttempts, CancellationToken cancellationToken);

    /// <summary><c>hit</c>: add <c>:timer</c> (available-at), add 0, increment, repair a counter that lost its expiry.</summary>
    Task<long> HitAsync(string key, int decaySeconds, CancellationToken cancellationToken);
}

/// <summary>
/// Design D26: Ewan's <c>throttle:api</c> — <c>Limit::perMinute(60)-&gt;by($userId ?: $ip)</c>, key
/// <c>md5('api' . $by)</c>, one counter authority shared with Laravel through Redis (§5.4).
/// </summary>
public sealed class LaravelRateLimiter(IRateLimitStore store)
{
    public const string Name = "api";
    public const int MaxAttempts = 60;
    public const int DecaySeconds = 60;

#pragma warning disable CA5351 // Laravel compatibility: the limiter key is md5('api' . $by), an identifier, not a security control.
    public static string Key(string? by) => Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(Name + by)));
#pragma warning restore CA5351

    /// <summary>
    /// <c>ThrottleRequests::handleRequest</c> before the controller: false when the request must be refused (Laravel
    /// throws a 429 that Ewan's handler renders as 403); otherwise the hit is counted.
    /// </summary>
    public async Task<bool> AttemptAsync(string? by, CancellationToken cancellationToken)
    {
        var key = Key(by);
        if (await store.TooManyAttemptsAsync(key, MaxAttempts, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        await store.HitAsync(key, DecaySeconds, cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary><c>X-RateLimit-Remaining</c> after the controller ran.</summary>
    public async Task<long> RemainingAsync(string? by, CancellationToken cancellationToken) =>
        MaxAttempts - await store.AttemptsAsync(Key(by), cancellationToken).ConfigureAwait(false);
}
