using System.Text.Json.Nodes;

namespace Ewan.Golden.Model;

/// <summary>A recorded golden (FR-002): normalised per-step results plus recording provenance.</summary>
public sealed record Golden(GoldenMetadata Metadata, IReadOnlyList<StepResult> Steps);

public sealed record GoldenMetadata(string Source, string LaravelRef, string MySqlVersion, string RecordedAtUtc, string Seed);

/// <summary>Everything observable about one request.</summary>
public sealed record StepResult(
    int Status,
    IReadOnlyDictionary<string, string> Headers,
    JsonNode? Body,
    string? TextBody,
    IReadOnlyList<RowChange> Db,
    IReadOnlyList<RedisChange> Redis,
    IReadOnlyList<SideEffect> SideEffects);

/// <summary>A row added, removed or changed in one table; values are canonical strings (null = SQL NULL).</summary>
public sealed record RowChange(
    string Table,
    string Kind,
    string Key,
    IReadOnlyDictionary<string, string?>? Before,
    IReadOnlyDictionary<string, string?>? After);

public sealed record RedisChange(int Database, string Key, string Kind, string? Before, string? After);

/// <summary>An outgoing call captured instead of being sent (push, SMS).</summary>
public sealed record SideEffect(string Host, string Method, string Path, JsonNode? Body, string? TextBody);
