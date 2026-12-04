namespace Ewan.ContractTests.Replay;

/// <summary>Serialises replay classes: they share the run's MySQL (design D17).</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ReplayGroup
{
    public const string Name = "ewan-replay";
}
