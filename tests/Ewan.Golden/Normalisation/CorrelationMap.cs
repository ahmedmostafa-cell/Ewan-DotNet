namespace Ewan.Golden.Normalisation;

/// <summary>
/// Assigns placeholders in order of first appearance so the same raw value gets the same placeholder everywhere
/// (body, DB diff, side effects) within one scenario run (design D16 "correlation-preserving").
/// </summary>
public sealed class CorrelationMap
{
    private readonly Dictionary<(string Kind, string Raw), string> _map = [];
    private readonly Dictionary<string, int> _counters = [];

    public string Placeholder(string kind, string raw)
    {
        ArgumentNullException.ThrowIfNull(kind);
        ArgumentNullException.ThrowIfNull(raw);
        if (_map.TryGetValue((kind, raw), out var existing))
        {
            return existing;
        }

        var next = _counters.GetValueOrDefault(kind) + 1;
        _counters[kind] = next;
        var placeholder = $"<{kind}#{next}>";
        _map[(kind, raw)] = placeholder;
        return placeholder;
    }

    public bool TryGet(string kind, string raw, out string placeholder) =>
        _map.TryGetValue((kind, raw), out placeholder!);
}
