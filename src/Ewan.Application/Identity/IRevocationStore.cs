namespace Ewan.Application.Identity;

/// <summary>
/// The JWT blacklist (tymon semantics): a token is revoked once its <c>jti</c> is revoked; revocations never expire.
/// </summary>
public interface IRevocationStore
{
    Task<bool> IsRevokedAsync(string jti, CancellationToken cancellationToken);

    /// <summary>tymon <c>Blacklist::addForever</c> (Ewan never issues <c>exp</c>, so every revocation is forever).</summary>
    Task RevokeAsync(string jti, CancellationToken cancellationToken);
}

/// <summary>Laravel-compatible identity settings (env-provided; never committed).</summary>
public sealed class LaravelIdentityOptions
{
    public const string Section = "Laravel";

    /// <summary><c>JWT_SECRET</c> — the raw HMAC key (not base64-decoded).</summary>
    public string JwtSecret { get; set; } = "";

    /// <summary><c>TRUSTED_PROXIES</c>: null = none, <c>*</c>, or an IP/CIDR list (which proxies' forwarded headers count).</summary>
    public string? TrustedProxies { get; set; }
}
