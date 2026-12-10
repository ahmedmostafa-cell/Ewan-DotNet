using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.Application.Errors;
using Ewan.Application.Features.Auth;
using Ewan.Application.Identity;
using Ewan.Application.Localization;
using Ewan.Domain.Model;

namespace Ewan.API.Compat.Auth;

/// <summary>
/// The request's <c>auth('api')</c> guard (tymon JWTGuard, design D10/D11): <see cref="UserAsync"/> is the optional
/// <c>user()</c> (an absent, invalid, expired, revoked or foreign-subject token is a guest); <see cref="RequireUserAsync"/>
/// is <c>auth:api</c> (401); <see cref="Login"/> is <c>JWTAuth::fromUser</c> + <c>login</c>; <see cref="LogoutAsync"/>
/// revokes the token forever (Ewan's own Redis keys, R-04). The user is resolved once per request (new schema).
/// </summary>
public sealed class LaravelAuth(
    IHttpContextAccessor accessor,
    LaravelIdentityOptions identity,
    IRevocationStore revocations,
    IUserDirectory users,
    TimeProvider clock)
{
    private bool _resolved;
    private User? _user;
    private JwtDecodeResult? _token;

    public async Task<User?> UserAsync(CancellationToken cancellationToken)
    {
        if (_resolved)
        {
            return _user;
        }

        _resolved = true;
        var context = Context();
        var input = context.LaravelInput();
        var raw = LaravelTokenParser.Parse(
            context.Request.Headers.Authorization.FirstOrDefault(),
            input.Query.TryGet("token", out var query) ? query : null,
            input.Get("token"));
        if (raw is null)
        {
            return null;
        }

        var decoded = LaravelJwt.Decode(raw, identity.JwtSecret, clock.GetUtcNow(), identity.JwtLifetime);
        if (!decoded.Valid || (decoded.Jti is not null && await revocations.IsRevokedAsync(decoded.Jti, cancellationToken).ConfigureAwait(false)))
        {
            return null;
        }

        _token = decoded;
        if (!decoded.SubjectModelMatches || !ulong.TryParse(decoded.Subject, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id))
        {
            return null;
        }

        _user = await users.FindByIdAsync(id, cancellationToken).ConfigureAwait(false);
        return _user;
    }

    public async Task<User> RequireUserAsync(CancellationToken cancellationToken) =>
        await UserAsync(cancellationToken).ConfigureAwait(false) ?? throw new UnauthenticatedException();

    /// <summary>Mints a token for <paramref name="user"/> (iss = this request's URL) and makes it the request's user.</summary>
    public string Login(User user)
    {
        var (token, jti) = Encode(user);
        _resolved = true;
        _user = user;
        _token = new JwtDecodeResult(true, user.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), jti, true, null)
        {
            ExpiresAt = clock.GetUtcNow() + identity.JwtLifetime,
        };
        return token;
    }

    /// <summary><c>JWTAuth::fromUser($user)</c>: a token for <paramref name="user"/>; the request's own user is unchanged.</summary>
    public string Mint(User user) => Encode(user).Token;

    private (string Token, string Jti) Encode(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        var jti = LaravelJwt.NewJti();
        return (LaravelJwt.Encode(LaravelJwt.UserClaims(RequestUrl(Context().Request), checked((ulong)user.Id), clock.GetUtcNow(), jti, identity.JwtLifetime), identity.JwtSecret), jti);
    }

    /// <summary><c>auth('api')-&gt;logout()</c>: revokes the current token (a token without jti cannot be revoked, as in Laravel).</summary>
    public async Task LogoutAsync(CancellationToken cancellationToken)
    {
        await UserAsync(cancellationToken).ConfigureAwait(false);
        var token = _token ?? throw new InvalidOperationException("Token could not be parsed from the request.");
        if (token.Jti is not null)
        {
            await revocations.RevokeAsync(token.Jti, token.ExpiresAt, cancellationToken).ConfigureAwait(false);
        }

        _user = null;
        _token = null;
    }

    /// <summary>Laravel <c>$request-&gt;url()</c>: scheme, host, path; no query; trailing slash trimmed.</summary>
    internal static string RequestUrl(HttpRequest request) =>
        (request.Scheme + "://" + request.Host.ToUriComponent() + request.PathBase.ToUriComponent() + request.Path.ToUriComponent()).TrimEnd('/');

    private HttpContext Context() => accessor.HttpContext ?? throw new InvalidOperationException("No current HTTP request.");
}

/// <summary>
/// Laravel's <c>auth:api</c> route middleware as an endpoint filter. Q-02 (QC F203): an inactive or banned client or
/// provider gets login's 403 on every request (Laravel checked only at login), except on the routes that sign out.
/// Q-05 (Q02-N1): an authenticated store route (<c>/api/provider/…</c>, <c>/api/v2/provider/…</c>) serves only store accounts;
/// any other account gets the 401 of Laravel's <c>ProviderMiddleware</c> (written, never registered), except on sign-out.
/// </summary>
public sealed class LaravelAuthFilter(LaravelAuth auth, RequestLocale locale) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        var user = await auth.RequireUserAsync(context.HttpContext.RequestAborted).ConfigureAwait(false);
        var endpoint = context.HttpContext.GetEndpoint();
        var signsOut = endpoint?.Metadata.GetMetadata<AllowsRefusedAccountMetadata>() is not null;
        if (!signsOut && user.AccountType != AccountTypes.Provider && IsStoreRoute(endpoint))
        {
            return new PhpJsonResult(Php.Obj(("status", "fail"), ("message", LaravelTranslator.Default.Get("api.auth.provider_account_required", locale.Value)), ("data", null)),
                StatusCodes.Status401Unauthorized);
        }

        if (AccountStanding.Of(user) is { } refusal && !signsOut)
        {
            return AccountStandingAnswer.For(refusal, user, locale.Value);
        }

        return await next(context).ConfigureAwait(false);
    }

    /// <summary>Q-05 (Q02-N1): a store route (<c>api/provider/*</c>, <c>api/v2/provider/*</c>), which only a store account may use.</summary>
    internal static bool IsStoreRoute(Endpoint? endpoint) =>
        (endpoint as RouteEndpoint)?.RoutePattern.RawText is { } pattern
        && ("/" + pattern.TrimStart('/')) is var path
        && (path.StartsWith("/api/provider/", StringComparison.Ordinal) || path.StartsWith("/api/v2/provider/", StringComparison.Ordinal));
}

public static class LaravelAuthEndpointExtensions
{
    /// <summary><c>-&gt;middleware('auth:api')</c> for a route or group.</summary>
    public static TBuilder RequireLaravelAuth<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.WithMetadata(LaravelAuthMetadata.Instance).AddEndpointFilter<TBuilder, LaravelAuthFilter>();
    }

    /// <summary>Lets an inactive or banned account call the route (logout), past the Q-02 standing check.</summary>
    public static TBuilder AllowRefusedAccount<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.WithMetadata(AllowsRefusedAccountMetadata.Instance);
    }
}

/// <summary>Marks an <c>auth:api</c> route (Laravel runs Authenticate before ThrottleRequests on it).</summary>
public sealed class LaravelAuthMetadata
{
    public static readonly LaravelAuthMetadata Instance = new();

    private LaravelAuthMetadata()
    {
    }
}
