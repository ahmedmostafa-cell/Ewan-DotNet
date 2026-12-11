using System.Security.Cryptography;
using System.Text;

namespace Ewan.Application.RateLimiting;

/// <summary>Laravel's cache-backed limiter primitives (<c>Illuminate\Cache\RateLimiter</c>) over Ewan's Redis store.</summary>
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
/// E-01 (E2E-01): the per-minute limit for requests counted per signed-in user, <c>Laravel:AuthenticatedRateLimit</c>
/// (default 240). Requests counted per client IP keep Laravel's <see cref="LaravelRateLimiter.MaxAttempts"/>.
/// </summary>
public sealed class RateLimitOptions
{
    public const int DefaultAuthenticatedPerMinute = 240;

    public int AuthenticatedPerMinute { get; init; } = DefaultAuthenticatedPerMinute;
}

/// <summary>
/// Design D26: Ewan's <c>throttle:api</c> — <c>Limit::perMinute(60)-&gt;by($userId ?: $ip)</c>, key
/// <c>md5('api' . $by)</c>, counted in Redis so every API instance shares one counter. The limit is chosen per request
/// (E-01): 60 per IP as in Laravel, <see cref="RateLimitOptions.AuthenticatedPerMinute"/> per signed-in user.
/// </summary>
public sealed class LaravelRateLimiter(IRateLimitStore store)
{
    public const string Name = "api";
    /// <summary>Laravel's <c>perMinute(60)</c>: the limit for requests counted per client IP.</summary>
    public const int MaxAttempts = 60;
    public const int DecaySeconds = 60;

#pragma warning disable CA5351 // Laravel compatibility: the limiter key is md5('api' . $by), an identifier, not a security control.
    public static string Key(string? by) => Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(Name + by)));
#pragma warning restore CA5351

    /// <summary>
    /// <c>ThrottleRequests::handleRequest</c> before the controller: false when the request must be refused (Laravel
    /// throws a 429 that Ewan's handler renders as 403); otherwise the hit is counted.
    /// </summary>
    public async Task<bool> AttemptAsync(string? by, int maxAttempts, CancellationToken cancellationToken)
    {
        var key = Key(by);
        if (await store.TooManyAttemptsAsync(key, maxAttempts, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        await store.HitAsync(key, DecaySeconds, cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary><c>X-RateLimit-Remaining</c> after the controller ran.</summary>
    public async Task<long> RemainingAsync(string? by, int maxAttempts, CancellationToken cancellationToken) =>
        maxAttempts - await store.AttemptsAsync(Key(by), cancellationToken).ConfigureAwait(false);
}
