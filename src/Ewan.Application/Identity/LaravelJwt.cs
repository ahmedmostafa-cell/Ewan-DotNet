using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Ewan.Application.Identity;

/// <summary>Outcome of decoding a bearer token the way tymon/jwt-auth (dev-develop, lcobucci 4.0.4) does.</summary>
public sealed record JwtDecodeResult(bool Valid, string? Subject, string? Jti, bool SubjectModelMatches, string? Failure)
{
    /// <summary>When the token stops being valid (its <c>exp</c>, or for a token without one its <c>iat</c> + the lifetime); null = never.</summary>
    public DateTimeOffset? ExpiresAt { get; init; }

    public static JwtDecodeResult Fail(string reason) => new(false, null, null, false, reason);
}

/// <summary>
/// Design D10: byte-compatible HS256 tokens. Encoding equals lcobucci's (header <c>{"typ":"JWT","alg":"HS256"}</c>,
/// claims in tymon's order, JSON with unescaped slashes/unicode, base64url without padding). Validation equals tymon's:
/// signature and <c>alg</c> HS256, numeric date claims, <c>exp</c> not past, <c>iat</c>/<c>nbf</c> not future, <c>sub</c>
/// required, missing <c>iss/iat/nbf</c> tolerated, missing <c>jti</c> = unrevocable, <c>prv</c> checked by the guard.
/// Verified against Laravel (tools/compat/identity-parity-probe.php).
/// </summary>
public static class LaravelJwt
{
    /// <summary><c>sha1('App\Models\User')</c> — the <c>prv</c> claim of <c>lock_subject</c> (recorded from Laravel).</summary>
    public const string UserSubjectHash = "23bd5c8949f600adb39e701c400872db7a5976f7";

    private const string Header = """{"typ":"JWT","alg":"HS256"}""";

    /// <summary>
    /// Claims of <c>JWTAuth::fromUser($user)</c>: iss = request URL, iat = nbf = now, random jti, sub, prv. Q-05 (escalation E7):
    /// with a <paramref name="lifetime"/>, <c>exp</c> = iat + lifetime in tymon's place (after iat); Laravel's ttl was null.
    /// </summary>
    public static IReadOnlyList<KeyValuePair<string, object>> UserClaims(string issuer, ulong userId, DateTimeOffset now, string jti, TimeSpan? lifetime = null)
    {
        ArgumentNullException.ThrowIfNull(issuer);
        ArgumentNullException.ThrowIfNull(jti);
        var timestamp = now.ToUnixTimeSeconds();
        var claims = new List<KeyValuePair<string, object>> { new("iss", issuer), new("iat", timestamp) };
        if (lifetime is { } ttl)
        {
            claims.Add(new("exp", timestamp + (long)ttl.TotalSeconds));
        }

        claims.AddRange([new("nbf", timestamp), new("jti", jti), new("sub", userId.ToString(CultureInfo.InvariantCulture)), new("prv", UserSubjectHash)]);
        return claims;
    }

    /// <summary>tymon <c>Str::random(16)</c>-shaped jti (alphanumeric).</summary>
    public static string NewJti() => RandomNumberGenerator.GetString("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789", 16);

    public static string Encode(IReadOnlyList<KeyValuePair<string, object>> claims, string secret)
    {
        ArgumentNullException.ThrowIfNull(claims);
        ArgumentException.ThrowIfNullOrEmpty(secret);
        var payload = new StringBuilder("{");
        foreach (var (name, value) in claims)
        {
            payload.Append(payload.Length > 1 ? "," : "").Append(JsonString(name)).Append(':').Append(value switch
            {
                string text => JsonString(text),
                long number => number.ToString(CultureInfo.InvariantCulture),
                int number => number.ToString(CultureInfo.InvariantCulture),
                _ => throw new NotSupportedException($"claim {name}: {value.GetType().Name}"),
            });
        }

        var unsigned = Base64Url(Encoding.UTF8.GetBytes(Header)) + "." + Base64Url(Encoding.UTF8.GetBytes(payload.Append('}').ToString()));
        return unsigned + "." + Base64Url(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(unsigned)));
    }

    /// <param name="lifetime">
    /// Q-05 (E7): a token without <c>exp</c> (every token Laravel issued) is refused once its <c>iat</c> is older than this, or at
    /// once when it has no <c>iat</c>; null keeps tymon's rule (no <c>exp</c> = never expires).
    /// </param>
    public static JwtDecodeResult Decode(string token, string secret, DateTimeOffset now, TimeSpan? lifetime = null)
    {
        ArgumentNullException.ThrowIfNull(token);
        ArgumentException.ThrowIfNullOrEmpty(secret);
        var parts = token.Split('.');
        if (parts.Length != 3
            || !TryBase64Url(parts[0], out var headerBytes) || !TryBase64Url(parts[1], out var payloadBytes) || !TryBase64Url(parts[2], out var signature)
            || !TryObject(headerBytes, out var header) || !TryObject(payloadBytes, out var payload))
        {
            return JwtDecodeResult.Fail("malformed");
        }

        using (header)
        using (payload)
        {
            var expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(parts[0] + "." + parts[1]));
            if (!header.RootElement.TryGetProperty("alg", out var alg) || alg.ValueKind != JsonValueKind.String || alg.GetString() != "HS256"
                || !CryptographicOperations.FixedTimeEquals(expected, signature))
            {
                return JwtDecodeResult.Fail("signature");
            }

            var claims = payload.RootElement;
            var seconds = now.ToUnixTimeSeconds();
            if (!TryDate(claims, "iat", out var iat) || !TryDate(claims, "nbf", out var nbf) || !TryDate(claims, "exp", out var exp))
            {
                return JwtDecodeResult.Fail("date-claim");
            }

            if (exp is null && lifetime is { } ttl)
            {
                // A token with neither exp nor iat cannot show its age: it counts as issued at the epoch (long expired).
                exp = (iat ?? 0) + ttl.TotalSeconds;
            }

            if (exp is { } expiry && expiry < seconds)
            {
                return JwtDecodeResult.Fail("expired");
            }

            if (iat > seconds || nbf > seconds)
            {
                return JwtDecodeResult.Fail("future");
            }

            if (!claims.TryGetProperty("sub", out var sub))
            {
                return JwtDecodeResult.Fail("sub");
            }

            var jti = claims.TryGetProperty("jti", out var id) ? Scalar(id) : null;
            var prvMatches = !claims.TryGetProperty("prv", out var prv) || Scalar(prv) == UserSubjectHash;
            return new JwtDecodeResult(true, Scalar(sub), jti, prvMatches, null) { ExpiresAt = exp is { } end ? DateTimeOffset.FromUnixTimeMilliseconds((long)(end * 1000)) : null };
        }
    }

    /// <summary>lcobucci date claims: absent, or a JSON number (seconds; fractions allowed).</summary>
    private static bool TryDate(JsonElement claims, string name, out double? value)
    {
        value = null;
        if (!claims.TryGetProperty(name, out var claim))
        {
            return true;
        }

        if (claim.ValueKind != JsonValueKind.Number)
        {
            return false;
        }

        value = claim.GetDouble();
        return true;
    }

    private static string Scalar(JsonElement element) =>
        element.ValueKind == JsonValueKind.String ? element.GetString()! : element.GetRawText();

    private static bool TryObject(byte[] json, out JsonDocument document)
    {
        try
        {
            document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                return true;
            }

            document.Dispose();
        }
        catch (JsonException)
        {
        }

        document = null!;
        return false;
    }

    private static bool TryBase64Url(string text, out byte[] bytes)
    {
        bytes = [];
        if (text.Length % 4 == 1 || text.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '-' or '_')))
        {
            return false;
        }

        var padded = text.Replace('-', '+').Replace('_', '/') + new string('=', (4 - (text.Length % 4)) % 4);
        bytes = Convert.FromBase64String(padded);
        return true;
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>PHP <c>json_encode</c> with JSON_UNESCAPED_SLASHES | JSON_UNESCAPED_UNICODE.</summary>
    private static string JsonString(string text)
    {
        var b = new StringBuilder("\"");
        foreach (var c in text)
        {
            b.Append(c switch
            {
                '"' => "\\\"",
                '\\' => "\\\\",
                '\n' => "\\n",
                '\r' => "\\r",
                '\t' => "\\t",
                '\b' => "\\b",
                '\f' => "\\f",
                (char)0x2028 or (char)0x2029 or < ' ' => "\\u" + ((int)c).ToString("x4", CultureInfo.InvariantCulture),
                _ => c.ToString(),
            });
        }

        return b.Append('"').ToString();
    }
}
