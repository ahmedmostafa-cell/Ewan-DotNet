using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Ewan.Golden.Model;

namespace Ewan.Golden.Normalisation;

/// <summary>
/// Applies a scenario's rules to one step's observations (design D16, spec S-003 FR-005). Every rule validates the
/// value before replacing it; a value that fails validation is a contract difference and throws.
/// DB diffs are normalised first so new ids correlate between the DB and the body.
/// </summary>
public sealed partial class Normaliser(string jwtSecret)
{
    private static readonly HashSet<string> TimestampColumns = new(StringComparer.Ordinal)
    {
        "created_at", "updated_at", "deleted_at", "email_verified_at", "read_at", "verified_at", "last_login_at",
    };

    public CorrelationMap Correlation { get; } = new();

    public StepResult Normalise(StepResult step, int stepIndex, IReadOnlyList<NormalisationRule> rules)
    {
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(rules);

        var db = step.Db.Select(NormaliseRow).ToList();
        var body = step.Body?.DeepClone();
        foreach (var rule in rules.Where(r => r.Step is null || r.Step == stepIndex))
        {
            if (body is not null)
            {
                Apply(body, rule.Path.Split('.'), 0, rule);
            }
        }

        return step with { Db = db, Body = body };
    }

    private RowChange NormaliseRow(RowChange row)
    {
        var key = row.Kind == "added" ? Correlation.Placeholder("id:" + row.Table, row.Key) : row.Key;
        return row with { Key = key, Before = NormaliseValues(row.Before), After = NormaliseValues(row.After, row.Kind == "added" ? row.Table : null) };
    }

    private Dictionary<string, string?>? NormaliseValues(IReadOnlyDictionary<string, string?>? values, string? addedTable = null)
    {
        if (values is null)
        {
            return null;
        }

        var result = new Dictionary<string, string?>(values.Count, StringComparer.Ordinal);
        foreach (var (column, value) in values)
        {
            if (value is not null && TimestampColumns.Contains(column))
            {
                Require(TimestampFormat.ToRegex(TimestampFormat.Database).IsMatch(value) || value == "0000-00-00 00:00:00",
                    $"db timestamp {column}='{value}' is not '{TimestampFormat.Database}'");
                result[column] = "<timestamp>";
            }
            else if (addedTable is not null && column == "id" && value is not null)
            {
                result[column] = Correlation.Placeholder("id:" + addedTable, value);
            }
            else
            {
                result[column] = value;
            }
        }

        return result;
    }

    private void Apply(JsonNode node, string[] segments, int index, NormalisationRule rule)
    {
        var (name, wildcard) = Parse(segments[index]);
        var last = index == segments.Length - 1;

        if (node is not JsonObject obj || !obj.TryGetPropertyValue(name, out var child) || child is null)
        {
            return;
        }

        if (wildcard)
        {
            if (child is not JsonArray array)
            {
                throw new NormalisationException($"rule {rule.Path}: '{name}' is not an array");
            }

            for (var i = 0; i < array.Count; i++)
            {
                if (array[i] is null)
                {
                    continue;
                }

                if (last)
                {
                    array[i] = Replace(array[i]!, rule);
                }
                else
                {
                    Apply(array[i]!, segments, index + 1, rule);
                }
            }

            return;
        }

        if (last)
        {
            obj[name] = Replace(child, rule);
        }
        else
        {
            Apply(child, segments, index + 1, rule);
        }
    }

    private JsonValue Replace(JsonNode value, NormalisationRule rule)
    {
        switch (rule.Kind)
        {
            case "jwt":
                {
                    var token = AsString(value, rule);
                    JwtValidator.Validate(token, jwtSecret);
                    return JsonValue.Create("<jwt>")!;
                }

            case "timestamp":
                {
                    var text = AsString(value, rule);
                    var format = rule.Argument ?? throw new NormalisationException($"rule {rule.Path}: timestamp needs a format");
                    Require(TimestampFormat.ToRegex(format).IsMatch(text), $"rule {rule.Path}: '{text}' does not match '{format}'");
                    return JsonValue.Create($"<timestamp:{format}>")!;
                }

            case "newId":
                {
                    Require(value is JsonValue v && v.GetValueKind() == JsonValueKind.Number,
                        $"rule {rule.Path}: newId must be a JSON number (type is contract)");
                    var table = rule.Argument ?? throw new NormalisationException($"rule {rule.Path}: newId needs a table");
                    var raw = value.ToJsonString();
                    Require(Correlation.TryGet("id:" + table, raw, out var placeholder),
                        $"rule {rule.Path}: id {raw} is not a row added to '{table}' in this step");
                    return JsonValue.Create(placeholder)!;
                }

            case "generatedFileName":
                {
                    var text = AsString(value, rule);
                    var match = GeneratedName().Match(text);
                    Require(match.Success, $"rule {rule.Path}: '{text}' has no generated file name");
                    var placeholder = Correlation.Placeholder("file", match.Value);
                    return JsonValue.Create(text.Replace(match.Value, placeholder, StringComparison.Ordinal))!;
                }

            default:
                throw new NormalisationException($"rule {rule.Path}: unknown kind '{rule.Kind}'");
        }
    }

    private static string AsString(JsonNode value, NormalisationRule rule)
    {
        Require(value is JsonValue v && v.GetValueKind() == JsonValueKind.String, $"rule {rule.Path}: expected a string ({rule.Kind})");
        return value.GetValue<string>();
    }

    private static (string Name, bool Wildcard) Parse(string segment) =>
        segment.EndsWith("[*]", StringComparison.Ordinal) ? (segment[..^3], true) : (segment, false);

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new NormalisationException(message);
        }
    }

    // Laravel's hashName(): 40 random alphanumerics + extension; GIFs: {uuid}___{original}.
    [GeneratedRegex(@"[A-Za-z0-9]{40}\.[A-Za-z0-9]{2,5}|[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}___[^/""]+")]
    private static partial Regex GeneratedName();
}
