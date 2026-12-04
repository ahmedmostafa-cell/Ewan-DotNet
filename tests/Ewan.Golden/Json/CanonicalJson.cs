using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Ewan.Golden.Json;

/// <summary>
/// One parser and one writer for both sides (plan clarification): key order, raw number text, types and nulls are
/// preserved; only string-escaping style is normalised (consumers cannot observe it).
/// </summary>
public static class CanonicalJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        NewLine = "\n", // platform-independent canonical text (deltas hold it verbatim)
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    private static readonly JsonNodeOptions NodeOptions = new() { PropertyNameCaseInsensitive = false };

    /// <summary>Parses a body; returns false (and no node) when it is not JSON.</summary>
    public static bool TryParse(string? text, out JsonNode? node)
    {
        node = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        try
        {
            node = JsonNode.Parse(text, NodeOptions, new JsonDocumentOptions { AllowTrailingCommas = false });
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static string Write(JsonNode? node) =>
        node is null ? "null" : node.ToJsonString(Options);
}
