using System.Data.Common;
using Ewan.Golden.Model;
using StackExchange.Redis;

namespace Ewan.Golden;

/// <summary>What a scenario runs against: Laravel (recorder) or .NET (replay). Both expose the same observations.</summary>
public interface IScenarioTarget
{
    HttpClient Http { get; }

    Task<DbConnection> OpenDatabaseAsync(CancellationToken cancellationToken);

    IConnectionMultiplexer? Redis { get; }

    /// <summary>Resets database (schema + seed), Redis and per-runtime caches before a scenario.</summary>
    Task ResetAsync(string seedSql, CancellationToken cancellationToken);

    /// <summary>Outgoing calls captured since the previous call to this method.</summary>
    Task<IReadOnlyList<SideEffect>> DrainSideEffectsAsync(CancellationToken cancellationToken);
}
