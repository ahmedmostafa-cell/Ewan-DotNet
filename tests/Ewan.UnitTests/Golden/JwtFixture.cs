using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ewan.Golden;
using Ewan.Golden.Normalisation;

namespace Ewan.UnitTests.Golden;

/// <summary>Builds Laravel/tymon-shaped tokens for harness tests.</summary>
internal static class JwtFixture
{
    public static string Token(
        IDictionary<string, object>? claims = null,
        string alg = "HS256",
        string secret = RecordingEnvironment.JwtSecret)
    {
        var payload = claims ?? Laravel();
        var header = Segment(new Dictionary<string, object> { ["typ"] = "JWT", ["alg"] = alg });
        var body = Segment(payload);
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var signature = Base64Url(hmac.ComputeHash(Encoding.ASCII.GetBytes(header + "." + body)));
        return header + "." + body + "." + signature;
    }

    public static Dictionary<string, object> Laravel() => new()
    {
        ["iss"] = "http://ewan.test/api/client/login",
        ["iat"] = 1733300000,
        ["nbf"] = 1733300000,
        ["jti"] = "abc123",
        ["sub"] = "7",
        ["prv"] = JwtValidator.UserProviderHash,
    };

    private static string Segment(object value) => Base64Url(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value)));

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
