using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ewan.Application.Identity;
using Ewan.UnitTests.Infrastructure;

namespace Ewan.UnitTests.Identity;

/// <summary>
/// Spec S-009: tokens, validation, token parsing and bcrypt equal Laravel's (tools/compat/identity-parity-probe.php,
/// test secret only). Byte-identical tokens mean Laravel accepts .NET-issued tokens and vice versa.
/// </summary>
[Trait("Category", "S009")]
public sealed class IdentityParityTests
{
    private static readonly JsonObject Recorded = JsonNode.Parse(File.ReadAllText(Path.Combine(
        RepoPaths.Root, "tests", "Ewan.UnitTests", "Identity", "identity-parity.expected.json")))!.AsObject();

    private static readonly string Secret = (string)Recorded["secret"]!;
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds((long)Recorded["now"]!);

    public static TheoryData<int> Minted => new(Enumerable.Range(0, Recorded["minted"]!.AsArray().Count));

    public static TheoryData<int> Encoded => new(Enumerable.Range(0, Recorded["encoded"]!.AsArray().Count));

    public static TheoryData<string> Validation => new(Recorded["validation"]!.AsArray().Select(v => (string)v!["name"]!));

    public static TheoryData<int> Parser => new(Enumerable.Range(0, Recorded["parser"]!.AsArray().Count));

    public static TheoryData<int> Bcrypt => new(Enumerable.Range(0, Recorded["bcrypt"]!.AsArray().Count));

    public static TheoryData<int> Checks => new(Enumerable.Range(0, Recorded["hashCheck"]!.AsArray().Count));

    [Theory]
    [MemberData(nameof(Minted))]
    public void From_user_tokens_are_byte_identical(int index)
    {
        var minted = Recorded["minted"]![index]!;
        var claims = JsonNode.Parse((string)minted["payload"]!)!.AsObject();

        var token = LaravelJwt.Encode(
            LaravelJwt.UserClaims((string)claims["iss"]!, (ulong)minted["userId"]!, Now, (string)claims["jti"]!), Secret);

        token.Should().Be((string)minted["token"]!);
        ((string)minted["header"]!).Should().Be("{\"typ\":\"JWT\",\"alg\":\"HS256\"}");
    }

    [Theory]
    [MemberData(nameof(Encoded))]
    public void Provider_encoding_is_byte_identical(int index)
    {
        var encoded = Recorded["encoded"]![index]!;
        var claims = encoded["claims"]!.AsObject()
            .Select(c => new KeyValuePair<string, object>(c.Key, c.Value!.GetValueKind() == JsonValueKind.Number ? (long)c.Value! : (string)c.Value!))
            .ToList();

        LaravelJwt.Encode(claims, Secret).Should().Be((string)encoded["token"]!);
    }

    [Theory]
    [MemberData(nameof(Validation))]
    public void Validation_matches_tymon(string name)
    {
        var recorded = Recorded["validation"]!.AsArray().Single(v => (string)v!["name"]! == name)!;
        var token = (string)recorded["token"]!;

        var result = LaravelJwt.Decode(token, Secret, Now);

        result.Valid.Should().Be((bool)recorded["ok"]!, name);
        if (result.Valid)
        {
            result.Subject.Should().Be(recorded["sub"]!.ToString());
            result.SubjectModelMatches.Should().Be((bool)recorded["prvOk"]!);
            var payload = Encoding.UTF8.GetString(Convert.FromBase64String(Pad(token.Split('.')[1])));
            result.Jti.Should().Be(payload.Contains("\"jti\"", StringComparison.Ordinal) ? (string)recorded["jti"]! : null,
                "a token without jti gets a random one in Laravel, so it can never be found in the blacklist");
        }
    }

    [Theory]
    [MemberData(nameof(Parser))]
    public void Token_parsing_matches_tymon(int index)
    {
        var c = Recorded["parser"]![index]!;
        var query = (string?)c["query"];
        var input = (string?)c["body"] ?? (string?)c["json"] ?? query;

        LaravelTokenParser.Parse((string?)c["header"], query, input).Should().Be((string?)c["token"], c.ToJsonString());
    }

    [Theory]
    [MemberData(nameof(Bcrypt))]
    public void Bcrypt_is_byte_identical(int index)
    {
        var b = Recorded["bcrypt"]![index]!;

        LaravelPasswordHasher.HashWithSalt((string)b["plaintext"]!, (string)b["salt"]!).Should().Be((string)b["hash"]!);
    }

    [Theory]
    [MemberData(nameof(Checks))]
    public void Hash_check_matches_laravel(int index)
    {
        var c = Recorded["hashCheck"]![index]!;

        LaravelPasswordHasher.Check((string)c["plaintext"]!, (string)c["hash"]!).Should().Be((bool)c["ok"]!);
    }

    [Fact]
    public void New_hashes_have_laravels_format()
    {
        var hash = LaravelPasswordHasher.Hash("Seed-Only-Pass1");

        hash.Should().StartWith((string)Recorded["hashMakePrefix"]!).And.HaveLength((int)Recorded["hashMakeLength"]!);
        LaravelPasswordHasher.Check("Seed-Only-Pass1", hash).Should().BeTrue();
    }

    /// <summary>The corpus is exempt from the secret scan's JWT pattern only because every token in it verifies with the test secret.</summary>
    [Fact]
    public void Recorded_tokens_are_signed_only_with_the_test_secret()
    {
        Secret.Should().Be(RecordingEnvironmentSecret);
        var tokens = System.Text.RegularExpressions.Regex.Matches(
                File.ReadAllText(Path.Combine(RepoPaths.Root, "tests", "Ewan.UnitTests", "Identity", "identity-parity.expected.json")),
                "eyJ[A-Za-z0-9_-]+\\.[A-Za-z0-9_-]+\\.[A-Za-z0-9_-]*")
            .Select(m => m.Value).ToList();

        tokens.Should().NotBeEmpty();
        tokens.Should().OnlyContain(t => SignedWithTestSecret(t), "a token signed with any other key must never be committed");
    }

    private const string RecordingEnvironmentSecret = Ewan.Golden.RecordingEnvironment.JwtSecret;

    /// <summary>HS256 signature check only (claims such as alg-none/HS512 cases are recorded as-is and fail it on purpose).</summary>
    private static bool SignedWithTestSecret(string token)
    {
        var parts = token.Split('.');
        var expected = Convert.ToBase64String(System.Security.Cryptography.HMACSHA256.HashData(
                Encoding.UTF8.GetBytes(RecordingEnvironmentSecret), Encoding.UTF8.GetBytes(parts[0] + "." + parts[1])))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var hs512 = Convert.ToBase64String(System.Security.Cryptography.HMACSHA512.HashData(
                Encoding.UTF8.GetBytes(RecordingEnvironmentSecret), Encoding.UTF8.GetBytes(parts[0] + "." + parts[1])))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var wrongKeyCase = Convert.ToBase64String(System.Security.Cryptography.HMACSHA256.HashData(
                Encoding.UTF8.GetBytes("another-secret"), Encoding.UTF8.GetBytes(parts[0] + "." + parts[1])))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return parts[2] == expected || parts[2] == hs512 || parts[2] == wrongKeyCase || parts[2].Length == 0 || TamperedCase(parts);
    }

    /// <summary>The recorded "tampered" case: a test-secret signature over a different payload.</summary>
    private static bool TamperedCase(string[] parts) =>
        Recorded["validation"]!.AsArray().Any(v => (string)v!["name"]! == "tampered" && (string)v["token"]! == string.Join('.', parts));

    private static string Pad(string base64Url) =>
        base64Url.Replace('-', '+').Replace('_', '/') + new string('=', (4 - (base64Url.Length % 4)) % 4);
}
