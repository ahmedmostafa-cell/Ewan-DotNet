using System.Text.Json.Nodes;
using Ewan.Golden;
using Ewan.Golden.Json;
using Ewan.Golden.Model;
using Ewan.Golden.Normalisation;

namespace Ewan.UnitTests.Golden;

/// <summary>Spec S-003 FR-005 / SC-004: rules validate before they mask; correlation is preserved.</summary>
[Trait("Category", "S003")]
public sealed class NormaliserTests
{
    private static StepResult Step(string body) =>
        new(200, new Dictionary<string, string>(), JsonNode.Parse(body), null, []);

    private static string Normalise(StepResult step, params NormalisationRule[] rules) =>
        CanonicalJson.Write(new Normaliser(RecordingEnvironment.JwtSecret).Normalise(step, 0, rules).Body);

    [Fact]
    public void Valid_laravel_jwt_is_masked()
    {
        var json = $$$"""{"data":{"token":"{{{JwtFixture.Token()}}}"}}""";
        Normalise(Step(json), new NormalisationRule("data.token", "jwt")).Should().Contain("\"<jwt>\"");
    }

    [Fact]
    public void A_dotnet_jwt_with_exp_after_iat_is_masked()
    {
        // Q-05 (E7): .NET's tokens expire; Laravel's never did.
        var claims = new Dictionary<string, object>(JwtFixture.Laravel()) { ["exp"] = 1733300000 + 2_592_000 };
        Normalise(Step($$"""{"token":"{{JwtFixture.Token(claims)}}"}"""), new NormalisationRule("token", "jwt")).Should().Contain("\"<jwt>\"");
    }

    [Theory]
    [InlineData("exp")]
    [InlineData("exp-text")]
    [InlineData("exp-object")]
    [InlineData("iat-text")]
    [InlineData("iat-object")]
    [InlineData("missing-prv")]
    [InlineData("wrong-prv")]
    [InlineData("numeric-sub")]
    [InlineData("wrong-alg")]
    [InlineData("bad-signature")]
    [InlineData("two-segments")]
    public void Invalid_jwt_is_a_contract_difference(string defect)
    {
        var claims = JwtFixture.Laravel();
        var token = defect switch
        {
            "exp" => JwtFixture.Token(new Dictionary<string, object>(claims) { ["exp"] = 1 }),
            "exp-text" => JwtFixture.Token(new Dictionary<string, object>(claims) { ["exp"] = "later" }),
            "exp-object" => JwtFixture.Token(new Dictionary<string, object>(claims) { ["exp"] = new Dictionary<string, object>() }),
            "iat-text" => JwtFixture.Token(new Dictionary<string, object>(claims) { ["iat"] = "then", ["exp"] = 1_800_000_000 }),
            "iat-object" => JwtFixture.Token(new Dictionary<string, object>(claims) { ["iat"] = new Dictionary<string, object>(), ["exp"] = 1_800_000_000 }),
            "missing-prv" => JwtFixture.Token(claims.Where(c => c.Key != "prv").ToDictionary()),
            "wrong-prv" => JwtFixture.Token(new Dictionary<string, object>(claims) { ["prv"] = "x" }),
            "numeric-sub" => JwtFixture.Token(new Dictionary<string, object>(claims) { ["sub"] = 7 }),
            "wrong-alg" => JwtFixture.Token(alg: "HS512"),
            "bad-signature" => JwtFixture.Token(secret: "another-secret-another-secret-another-secret"),
            _ => "a.b",
        };

        var act = () => Normalise(Step($$"""{"token":"{{token}}"}"""), new NormalisationRule("token", "jwt"));

        act.Should().Throw<NormalisationException>();
    }

    [Theory]
    [InlineData("2026-12-04 10:11:12", "Y-m-d H:i:s", true)]
    [InlineData("04/12/2026", "d/m/Y", true)]
    [InlineData("10:11 am", "H:i a", true)]
    [InlineData("10:11 AM", "H:i A", true)]
    [InlineData("2026-12-04T10:11:12.000000Z", TimestampFormat.Iso8601Micros, true)]
    [InlineData("2026-12-04T10:11:12Z", TimestampFormat.Iso8601Micros, false)]
    [InlineData("2026-12-04", "Y-m-d H:i:s", false)]
    public void Timestamp_rule_checks_the_exact_format(string value, string format, bool valid)
    {
        var act = () => Normalise(Step($$"""{"at":"{{value}}"}"""), new NormalisationRule("at", "timestamp", format));

        if (valid)
        {
            act().Should().Contain($"<timestamp:{format}>");
        }
        else
        {
            act.Should().Throw<NormalisationException>();
        }
    }

    [Fact]
    public void Timestamp_rule_requires_a_format() =>
        FluentActions.Invoking(() => Normalise(Step("""{"at":"x"}"""), new NormalisationRule("at", "timestamp")))
            .Should().Throw<NormalisationException>();

    [Fact]
    public void New_ids_are_masked_and_correlated_by_value()
    {
        var rules = new[] { new NormalisationRule("data.id", "newId", "orders"), new NormalisationRule("data.again", "newId", "orders"), new NormalisationRule("data.other", "newId", "orders") };

        Normalise(Step("""{"data":{"id":41,"again":41,"other":42}}"""), rules)
            .Should().Contain("\"id\": \"<id:orders#1>\"").And.Contain("\"again\": \"<id:orders#1>\"").And.Contain("\"other\": \"<id:orders#2>\"");
    }

    [Fact]
    public void A_retyped_id_fails() =>
        FluentActions.Invoking(() => Normalise(Step("""{"data":{"id":"41"}}"""), new NormalisationRule("data.id", "newId", "orders")))
            .Should().Throw<NormalisationException>();

    [Fact]
    public void New_id_rule_requires_a_table() =>
        FluentActions.Invoking(() => Normalise(Step("""{"id":1}"""), new NormalisationRule("id", "newId")))
            .Should().Throw<NormalisationException>();

    [Fact]
    public void Generated_file_names_correlate_inside_urls()
    {
        const string name = "abcdefghijABCDEFGHIJabcdefghijABCDEFGHIJ.jpg";
        var json = $$"""{"a":"http://ewan.test/storage/images/x/{{name}}","b":["http://ewan.test/storage/{{name}}"]}""";

        var result = Normalise(Step(json), new NormalisationRule("a", "generatedFileName"), new NormalisationRule("b[*]", "generatedFileName"));

        result.Should().Contain("http://ewan.test/storage/images/x/<file#1>").And.Contain("http://ewan.test/storage/<file#1>");
        FluentActions.Invoking(() => Normalise(Step("""{"a":"plain.jpg"}"""), new NormalisationRule("a", "generatedFileName")))
            .Should().Throw<NormalisationException>();
    }

    [Fact]
    public void Rules_only_apply_to_their_step_and_skip_missing_paths()
    {
        var step = Step("""{"data":{"token":"not-a-jwt"},"items":[null,{"at":"x"}]}""");
        var normaliser = new Normaliser("s");

        var otherStep = normaliser.Normalise(step, 0, [new NormalisationRule("data.token", "jwt", Step: 1)]);
        CanonicalJson.Write(otherStep.Body).Should().Contain("not-a-jwt");

        normaliser.Normalise(step, 0, [new NormalisationRule("data.missing.deeper", "jwt"), new NormalisationRule("absent[*]", "jwt")])
            .Should().NotBeNull();
        normaliser.Normalise(step with { Body = null }, 0, [new NormalisationRule("x", "jwt")]).Body.Should().BeNull();
    }

    [Fact]
    public void Wildcard_and_type_errors_are_reported()
    {
        FluentActions.Invoking(() => Normalise(Step("""{"items":{"a":1}}"""), new NormalisationRule("items[*]", "jwt")))
            .Should().Throw<NormalisationException>();
        FluentActions.Invoking(() => Normalise(Step("""{"token":5}"""), new NormalisationRule("token", "jwt")))
            .Should().Throw<NormalisationException>();
        FluentActions.Invoking(() => Normalise(Step("""{"x":"y"}"""), new NormalisationRule("x", "mystery")))
            .Should().Throw<NormalisationException>();
        Normalise(Step("""{"items":[{"at":"2026-12-04"},null]}"""), new NormalisationRule("items[*].at", "timestamp", "Y-m-d"))
            .Should().Contain("<timestamp:Y-m-d>");
    }

    [Fact]
    public void Arguments_are_checked()
    {
        FluentActions.Invoking(() => new Normaliser("s").Normalise(null!, 0, [])).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new Normaliser("s").Normalise(Step("{}"), 0, null!)).Should().Throw<ArgumentNullException>();
    }
}
