namespace Ewan.Application.Identity;

/// <summary>
/// Design D11 / §5.4: the JWT blacklist shared with Laravel's compatibility storage — a token is revoked when its
/// <c>jti</c> has the <c>forever</c> entry, or <c>sha1(jti)</c> is in the exported legacy set.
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

    /// <summary><c>TRUSTED_PROXIES</c> (laravel-compat <c>config/trustedproxy.php</c>): null = none, <c>*</c>, or IP/CIDR list.</summary>
    public string? TrustedProxies { get; set; }
}
