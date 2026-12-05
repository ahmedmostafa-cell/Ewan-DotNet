using Ewan.Golden.Model;

namespace Ewan.Golden;

/// <summary>What a scenario runs against: Laravel (recorder) or .NET (replay). Both expose the same observations.</summary>
public interface IScenarioTarget
{
    HttpClient Http { get; }

    /// <summary>Resets the target's data to the scenario's named seed (each side resolves the name for its own schema).</summary>
    Task ResetAsync(string seed, CancellationToken cancellationToken);

    /// <summary>Outgoing calls captured since the previous call to this method.</summary>
    Task<IReadOnlyList<SideEffect>> DrainSideEffectsAsync(CancellationToken cancellationToken);
}
