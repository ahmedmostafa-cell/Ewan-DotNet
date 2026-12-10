namespace Ewan.Application.Identity;

/// <summary>
/// The JWT blacklist (tymon semantics): a token is revoked once its <c>jti</c> is revoked. Q-05 (E7): a revocation lasts as
/// long as the token it revokes.
/// </summary>
public interface IRevocationStore
{
    Task<bool> IsRevokedAsync(string jti, CancellationToken cancellationToken);

    /// <summary>Revokes <paramref name="jti"/> until <paramref name="until"/> (the token's end); null = forever (tymon <c>addForever</c>).</summary>
    Task RevokeAsync(string jti, DateTimeOffset? until, CancellationToken cancellationToken);
}

/// <summary>Laravel-compatible identity settings (env-provided; never committed).</summary>
public sealed class LaravelIdentityOptions
{
    public const string Section = "Laravel";

    /// <summary><c>JWT_SECRET</c> — the raw HMAC key (not base64-decoded).</summary>
    public string JwtSecret { get; set; } = "";

    /// <summary><c>TRUSTED_PROXIES</c>: null = none, <c>*</c>, or an IP/CIDR list (which proxies' forwarded headers count).</summary>
    public string? TrustedProxies { get; set; }

    /// <summary>Q-05 (E7): <c>Laravel:JwtTtlMinutes</c>, how long a token lives (default 43,200 = 30 days; Laravel's ttl was null).</summary>
    public int JwtTtlMinutes { get; set; } = DefaultJwtTtlMinutes;

    public const int DefaultJwtTtlMinutes = 43_200;

    public TimeSpan JwtLifetime => TimeSpan.FromMinutes(JwtTtlMinutes);
}
