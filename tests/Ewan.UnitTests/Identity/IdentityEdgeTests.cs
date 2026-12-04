using System.Text;
using Ewan.Application.Identity;

namespace Ewan.UnitTests.Identity;

/// <summary>Spec S-009: codec, parser and hasher edge paths beyond the recorded Laravel corpus.</summary>
[Trait("Category", "S009")]
public sealed class IdentityEdgeTests
{
    private const string Secret = "edge-secret";
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_764_851_400);

    [Fact]
    public void Encoding_escapes_like_php_with_unescaped_slashes_and_unicode()
    {
        var token = LaravelJwt.Encode([new("a", "q\"b\\s/é\n\r\t\b\f" + (char)1 + (char)0x2028), new("n", 7)], Secret);
        var payload = Encoding.UTF8.GetString(Convert.FromBase64String(Pad(token.Split('.')[1])));

        payload.Should().Be("{\"a\":\"q\\\"b\\\\s/é\\n\\r\\t\\b\\f" + "\\" + "u0001" + "\\" + "u2028\",\"n\":7}");
        FluentActions.Invoking(() => LaravelJwt.Encode([new("x", 1.5)], Secret)).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => LaravelJwt.Encode(null!, Secret)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => LaravelJwt.Encode([], "")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => LaravelJwt.UserClaims(null!, 1, Now, "j")).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => LaravelJwt.UserClaims("i", 1, Now, null!)).Should().Throw<ArgumentNullException>();
        LaravelJwt.NewJti().Should().MatchRegex("^[A-Za-z0-9]{16}$");
    }

    public static TheoryData<string, string> Rejected => new()
    {
        { Craft("""{"typ":"JWT"}""", """{"sub":"1"}"""), "signature" },
        { Craft("""{"alg":5}""", """{"sub":"1"}"""), "signature" },
        { Craft("""[1]""", """{"sub":"1"}"""), "malformed" },
        { Craft("""{"alg":"HS256"}""", """{"sub":"1","nbf":"x"}"""), "date-claim" },
        { Craft("""{"alg":"HS256"}""", """{"sub":"1","exp":1764851399.5}"""), "expired" },
        { "abcde.e30.e30", "malformed" },
        { "e30.e30", "malformed" },
    };

    [Theory]
    [MemberData(nameof(Rejected))]
    public void Decoding_rejects_like_tymon(string token, string reason) =>
        LaravelJwt.Decode(token, Secret, Now).Failure.Should().Be(reason);

    [Fact]
    public void Decoding_accepts_fractional_dates_and_numeric_subjects()
    {
        var result = LaravelJwt.Decode(Craft("""{"alg":"HS256"}""", """{"sub":12,"jti":7,"nbf":1764851399.5}"""), Secret, Now);

        result.Valid.Should().BeTrue();
        result.Subject.Should().Be("12");
        result.Jti.Should().Be("7");
        FluentActions.Invoking(() => LaravelJwt.Decode(null!, Secret, Now)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => LaravelJwt.Decode("a.b.c", "", Now)).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Parser_skips_falsy_values_and_rejects_array_tokens()
    {
        LaravelTokenParser.Parse(null, "0", "t").Should().Be("t");
        LaravelTokenParser.Parse("Bearer 0", null, null).Should().BeNull();
        FluentActions.Invoking(() => LaravelTokenParser.Parse(null, new object(), null)).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Hasher_guards_its_inputs()
    {
        LaravelPasswordHasher.Check("x", null).Should().BeFalse();
        LaravelPasswordHasher.Check("x", "$2y$10$short").Should().BeFalse();
        FluentActions.Invoking(() => LaravelPasswordHasher.Hash(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => LaravelPasswordHasher.HashWithSalt(null!, "s")).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => LaravelPasswordHasher.HashWithSalt("p", null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => LaravelPasswordHasher.Check(null!, "h")).Should().Throw<ArgumentNullException>();
    }

    private static string Craft(string header, string payload)
    {
        var unsigned = B64(Encoding.UTF8.GetBytes(header)) + "." + B64(Encoding.UTF8.GetBytes(payload));
        return unsigned + "." + B64(System.Security.Cryptography.HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), Encoding.UTF8.GetBytes(unsigned)));
    }

    private static string B64(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string Pad(string base64Url) =>
        base64Url.Replace('-', '+').Replace('_', '/') + new string('=', (4 - (base64Url.Length % 4)) % 4);
}
