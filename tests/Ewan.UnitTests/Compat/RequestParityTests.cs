using System.Text.Json.Nodes;
using Ewan.API.Compat.Input;
using Ewan.UnitTests.Infrastructure;

namespace Ewan.UnitTests.Compat;

/// <summary>
/// Spec S-006: .NET input parsing equals Laravel 8's for every recorded case (tools/compat/request-parity-probe.php
/// drives Laravel's own Request + TrimStrings + ConvertEmptyStringsToNull + Symfony method override).
/// </summary>
[Trait("Category", "S006")]
public sealed class RequestParityTests
{
    private static readonly JsonObject Expected = JsonNode.Parse(File.ReadAllText(Path.Combine(
        RepoPaths.Root, "tests", "Ewan.UnitTests", "Compat", "request-parity.expected.json")))!["cases"]!.AsObject();

    private static readonly JsonArray Cases = JsonNode.Parse(File.ReadAllText(Path.Combine(
        RepoPaths.Root, "tools", "compat", "request-parity-cases.json")))!.AsArray();

    public static TheoryData<string> CaseIds => new(Cases.Select(c => (string)c!["id"]!));

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void Dotnet_parses_input_like_laravel(string caseId)
    {
        var parityCase = Cases.Single(c => (string)c!["id"]! == caseId)!;
        var expected = Expected[caseId]!;

        var query = LaravelInputTransforms.Apply(RequestInputReader.Query(QueryString(Pairs(parityCase["query"]))));
        var body = LaravelInputTransforms.Apply((string)parityCase["kind"]! switch
        {
            "form" or "multipart" => PhpFormParser.Parse(Pairs(parityCase["body"])),
            "json" => RequestInputReader.FromJson((string)parityCase["json"]!),
            _ => new PhpMap(),
        });
        var header = Pairs(parityCase["headers"]).Where(h => h.Key == "X-HTTP-METHOD-OVERRIDE").Select(h => h.Value).FirstOrDefault();

        var method = MethodOverride.Resolve((string)parityCase["method"]!, header, body, query);

        if (expected["error"] is not null)
        {
            method.Should().BeNull("Laravel rejects this override");
            return;
        }

        method.Should().Be((string)expected["method"]!);
        JsonNode.DeepEquals(PhpEncoding.Encode(LaravelInputMiddleware.Union(body, query)), expected["all"])
            .Should().BeTrue($"input for {caseId}: expected {expected["all"]!.ToJsonString()}, got {PhpEncoding.Encode(LaravelInputMiddleware.Union(body, query))!.ToJsonString()}");
    }

    private static List<KeyValuePair<string, string>> Pairs(JsonNode? node) =>
        node is null ? [] : node.AsArray().Select(p => new KeyValuePair<string, string>((string)p![0]!, (string)p[1]!)).ToList();

    private static string QueryString(List<KeyValuePair<string, string>> pairs) =>
        string.Join("&", pairs.Select(p => Uri.EscapeDataString(p.Key) + "=" + Uri.EscapeDataString(p.Value)));
}
