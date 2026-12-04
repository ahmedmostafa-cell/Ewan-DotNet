using System.Text.Json.Nodes;
using Ewan.Application.Validation;
using Ewan.UnitTests.Infrastructure;

namespace Ewan.UnitTests.Localization;

/// <summary>
/// Spec S-008: validation messages equal Laravel 8.83's for every rule message in Ewan's lang files, in ar / en / an
/// unknown locale (recorded by tools/compat/validation-parity-probe.php through Validator::makeReplacements(getMessage())).
/// </summary>
[Trait("Category", "S008")]
public sealed class ValidationParityTests
{
    private static readonly JsonObject Recorded = JsonNode.Parse(File.ReadAllText(Path.Combine(
        RepoPaths.Root, "tests", "Ewan.UnitTests", "Localization", "validation-parity.expected.json")))!.AsObject();

    public static TheoryData<int> Cases => new(Enumerable.Range(0, Recorded["cases"]!.AsArray().Count));

    [Theory]
    [MemberData(nameof(Cases))]
    public void Message_matches_laravel(int index)
    {
        var c = Recorded["cases"]![index]!.AsObject();
        var data = (Dictionary<string, object?>)ToClr(Recorded["baseData"])!;
        foreach (var (key, value) in c["data"] is JsonObject extra ? extra : [])
        {
            data[key] = ToClr(value);
        }

        foreach (var (key, kb) in c["filesKb"]!.AsObject())
        {
            data[key] = new FakeFile((long)kb! * 1024);
        }

        var scope = new ValidationScope(
            (string)c["locale"]!,
            path => Lookup(data, path),
            c["rules"]!.AsObject().ToDictionary(r => r.Key, r => (string)r.Value!),
            c["messages"]!.AsObject().ToDictionary(m => m.Key, m => m.Value is JsonObject perType
                ? (object)perType.ToDictionary(t => t.Key, t => (string)t.Value!)
                : (string)m.Value!),
            c["attributes"]!.AsObject().ToDictionary(a => a.Key, a => (string)a.Value!));
        var formatter = new LaravelValidationMessages(scope);
        var parameters = c["parameters"]!.AsArray().Select(p => (string)p!).ToList();

        var format = () => formatter.Format((string)c["attribute"]!, (string)c["rule"]!, parameters);

        if (c["message"] is JsonObject failure)
        {
            format.Should().Throw<InvalidOperationException>().WithMessage((string)failure["text"]!);
        }
        else
        {
            format().Should().Be((string)c["message"]!, $"{c["locale"]} {c["attribute"]} {c["rule"]}");
        }
    }

    /// <summary><c>Arr::get($data, $path)</c> over the test's nested data.</summary>
    private static object? Lookup(object? node, string path)
    {
        if (node is Dictionary<string, object?> map && map.TryGetValue(path, out var direct))
        {
            return direct;
        }

        foreach (var segment in path.Split('.'))
        {
            node = node switch
            {
                Dictionary<string, object?> m => m.GetValueOrDefault(segment),
                List<object?> list when int.TryParse(segment, out var i) && i < list.Count => list[i],
                _ => null,
            };
        }

        return node;
    }

    private static object? ToClr(JsonNode? node) => node switch
    {
        null => null,
        JsonObject obj => obj.ToDictionary(p => p.Key, p => ToClr(p.Value)),
        JsonArray arr => arr.Select(ToClr).ToList(),
        JsonValue v when v.TryGetValue<bool>(out var flag) => flag,
        JsonValue v when v.TryGetValue<long>(out var whole) => whole,
        JsonValue v when v.TryGetValue<double>(out var real) => real,
        _ => node.GetValue<string>(),
    };

    private sealed record FakeFile(long Length) : IUploadedFile;
}
