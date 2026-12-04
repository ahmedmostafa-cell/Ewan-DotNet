namespace Ewan.ContractTests;

/// <summary>The golden-contract harness arrives in S-003; this keeps the project exercised by CI until then.</summary>
[Trait("Category", "S001")]
public sealed class ContractHarnessPlaceholderTests
{
    [Fact]
    public void Contract_project_references_the_api_assembly() =>
        typeof(Ewan.API.ApiAssemblyMarker).Assembly.GetName().Name.Should().Be("Ewan.API");
}
