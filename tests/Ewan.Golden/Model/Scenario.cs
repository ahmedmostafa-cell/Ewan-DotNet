using System.Text.Json.Nodes;

namespace Ewan.Golden.Model;

/// <summary>A scripted scenario (spec S-003 FR-001): ordered HTTP steps run against Laravel (recording) or .NET (replay).</summary>
public sealed record Scenario(
    string Story,
    string RouteId,
    string Name,
    string Seed,
    IReadOnlyList<ScenarioStep> Steps,
    IReadOnlyList<NormalisationRule>? Rules = null);

/// <summary>One request. Exactly one of <see cref="Json"/> / <see cref="Form"/> may be set.</summary>
public sealed record ScenarioStep(
    string Method,
    string Path,
    IReadOnlyDictionary<string, string>? Headers = null,
    JsonNode? Json = null,
    IReadOnlyList<FormField>? Form = null,
    IReadOnlyDictionary<string, string>? Captures = null);

/// <summary>A form field; PHP bracket keys (<c>ar[name]</c>) and <c>_method</c> are sent as-is.</summary>
public sealed record FormField(string Name, string Value);

/// <summary>
/// A path-specific normalisation rule (FR-005). <see cref="Path"/> is a dotted body path with <c>[*]</c> wildcards
/// (e.g. <c>data.items[*].created_at</c>); <see cref="Kind"/> is <c>jwt</c>, <c>timestamp</c>, <c>newId</c> or
/// <c>generatedFileName</c>; <see cref="Argument"/> carries the timestamp format or the table for <c>newId</c>.
/// <see cref="Step"/> limits the rule to one step (zero-based); null applies it to every step.
/// </summary>
public sealed record NormalisationRule(string Path, string Kind, string? Argument = null, int? Step = null);
