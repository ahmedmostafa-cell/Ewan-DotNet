using System.Text.Json.Nodes;

namespace Ewan.Golden.Model;

/// <summary>A recorded golden (FR-002): normalised per-step results plus recording provenance.</summary>
public sealed record Golden(GoldenMetadata Metadata, IReadOnlyList<StepResult> Steps);

public sealed record GoldenMetadata(string Source, string LaravelRef, string MySqlVersion, string RecordedAtUtc, string Seed);

/// <summary>
/// What a consumer observes about one request (rev 4: the response contract) — status, contract headers, body and the
/// push/SMS calls that reach users' phones. Database and Redis effects are verified by behaviour tests instead.
/// </summary>
public sealed record StepResult(
    int Status,
    IReadOnlyDictionary<string, string> Headers,
    JsonNode? Body,
    string? TextBody,
    IReadOnlyList<SideEffect> SideEffects);

/// <summary>An outgoing call captured instead of being sent (push, SMS).</summary>
public sealed record SideEffect(string Host, string Method, string Path, JsonNode? Body, string? TextBody);
