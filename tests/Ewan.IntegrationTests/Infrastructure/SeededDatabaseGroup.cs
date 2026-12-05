namespace Ewan.IntegrationTests.Infrastructure;

/// <summary>
/// Test classes that reset and seed a whole database run one after another, so the R-02 seeding-time budget is measured
/// without other seedings competing for the same machine.
/// </summary>
[CollectionDefinition(Name)]
public sealed class SeededDatabaseGroup
{
    public const string Name = "seeded-database";
}
