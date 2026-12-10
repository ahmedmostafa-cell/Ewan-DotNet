using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace Ewan.Golden.Normalisation;

/// <summary>
/// Validates a token the way design D10 requires before it may be masked: HS256, Laravel/tymon claims
/// (<c>iss, iat, nbf, sub, jti, prv</c>), <c>prv = sha1("App\Models\User")</c>, valid signature. Laravel's tokens have no
/// <c>exp</c>; since Q-05 (escalation E7) .NET's do, and an <c>exp</c> must then be a number after <c>iat</c>.
/// </summary>
public static class JwtValidator
{
    public static readonly string[] RequiredClaims = ["iss", "iat", "nbf", "sub", "jti", "prv"];

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms",
        Justification = "Compatibility, not security: tymon/jwt-auth's prv claim is defined as sha1 of the user model class (design D10).")]
    public static readonly string UserProviderHash = Convert.ToHexStringLower(SHA1.HashData(Encoding.UTF8.GetBytes("App\\Models\\User")));

    public static void Validate(string token, string secret)
    {
        ArgumentNullException.ThrowIfNull(token);
        var parts = token.Split('.');
        if (parts.Length != 3)
        {
            throw new NormalisationException($"jwt: expected 3 segments, got {parts.Length}");
        }

        var header = JsonNode.Parse(Decode(parts[0]))!;
        if ((string?)header["alg"] != "HS256")
        {
            throw new NormalisationException($"jwt: alg must be HS256, got {(string?)header["alg"]}");
        }

        var payload = JsonNode.Parse(Decode(parts[1]))!.AsObject();
        foreach (var claim in RequiredClaims)
        {
            if (!payload.ContainsKey(claim))
            {
                throw new NormalisationException($"jwt: missing claim '{claim}'");
            }
        }

        if (payload.TryGetPropertyValue("exp", out var exp)
            && !(exp is JsonValue expiry && payload["iat"] is JsonValue issued && expiry.TryGetValue<long>(out var end) && issued.TryGetValue<long>(out var start) && end > start))
        {
            throw new NormalisationException("jwt: an 'exp' claim must be a number after 'iat' (Q-05, E7)");
        }

        if ((string?)payload["prv"] != UserProviderHash)
        {
            throw new NormalisationException("jwt: prv claim is not sha1(App\\Models\\User)");
        }

        if (payload["sub"] is not JsonValue sub || sub.GetValueKind() != System.Text.Json.JsonValueKind.String)
        {
            throw new NormalisationException("jwt: sub must be a string");
        }

        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var expected = Base64Url(hmac.ComputeHash(Encoding.ASCII.GetBytes(parts[0] + "." + parts[1])));
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(parts[2])))
        {
            throw new NormalisationException("jwt: signature does not verify with the shared secret");
        }
    }

    /// <summary>
    /// A fixture token for user <paramref name="subject"/> (scenarios write <c>{{jwt:1}}</c>; committing a real-looking
    /// token is refused by the secret scan): Laravel's claims, fixed times and jti, signed with <paramref name="secret"/>.
    /// </summary>
    public static string Mint(string subject, string secret)
    {
        var header = Base64Url(Encoding.UTF8.GetBytes("""{"typ":"JWT","alg":"HS256"}"""));
        var payload = Base64Url(Encoding.UTF8.GetBytes(
            $$"""{"iss":"http://ewan.test/api/dashboard/login","iat":1764547200,"nbf":1764547200,"jti":"GoldenFixture{{subject}}","sub":"{{subject}}","prv":"{{UserProviderHash}}"}"""));
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        return header + "." + payload + "." + Base64Url(hmac.ComputeHash(Encoding.ASCII.GetBytes(header + "." + payload)));
    }

    private static string Decode(string segment)
    {
        var padded = segment.Replace('-', '+').Replace('_', '/');
        padded += new string('=', (4 - (padded.Length % 4)) % 4);
        return Encoding.UTF8.GetString(Convert.FromBase64String(padded));
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
