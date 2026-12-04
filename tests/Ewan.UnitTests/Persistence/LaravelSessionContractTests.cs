using Ewan.Infrastructure.Persistence.Session;

namespace Ewan.UnitTests.Persistence;

/// <summary>Design D28 / spec FR-014: the session contract is declared once, exactly as Laravel issues it.</summary>
[Trait("Category", "S001")]
public sealed class LaravelSessionContractTests
{
    [Fact]
    public void Contract_holds_exactly_laravels_two_statements_in_order()
    {
        LaravelSessionContract.Statements.Should().Equal(
            "SET NAMES utf8 COLLATE utf8_unicode_ci",
            "SET SESSION sql_mode='NO_ENGINE_SUBSTITUTION'");
    }
}
