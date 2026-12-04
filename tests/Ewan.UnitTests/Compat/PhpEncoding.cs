using System.Text.Json.Nodes;
using Ewan.API.Compat.Input;

namespace Ewan.UnitTests.Compat;

/// <summary>Encodes a <see cref="PhpMap"/> like tools/compat/request-parity-probe.php encodes PHP arrays.</summary>
internal static class PhpEncoding
{
    public static JsonNode? Encode(object? value) => value switch
    {
        PhpMap map => new JsonObject
        {
            ["map"] = new JsonArray(map.Entries.Select(e => (JsonNode)new JsonArray(Key(e.Key), Encode(e.Value))).ToArray()),
        },
        null => null,
        string s => JsonValue.Create(s),
        long l => JsonValue.Create(l),
        double d => new JsonObject { ["float"] = JsonValue.Create(d) },
        bool b => JsonValue.Create(b),
        _ => throw new InvalidOperationException(value.GetType().Name),
    };

    private static JsonValue Key(object key) => key is long l ? JsonValue.Create(l) : JsonValue.Create((string)key);
}
