using Ewan.Application.Features.Auth;

namespace Ewan.UnitTests.Features;

/// <summary><c>!(wallet.balance &lt;= setting('min_provider_wallet'))</c> under PHP 8 loose comparison (S-028).</summary>
[Trait("Category", "S028")]
public sealed class ProviderArrearsRuleTests
{
    public static TheoryData<double?, object?, bool> Cases => new()
    {
        { null, "0", false },      // no wallet: null <= anything
        { 50, "0", true },
        { 0, "0", false },
        { 15, "15.00", false },    // numeric strings compare as numbers
        { 15.5, " 15 ", true },
        { 5, false, true },        // setting absent: the balance as a boolean
        { 0, false, false },
        { 5, "abc", false },       // non-numeric: "5" vs "abc" as strings
        { 5, "", true },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void Is_paying_follows_php8_loose_comparison(double? balance, object? minimum, bool expected) =>
        ProviderArrearsRule.IsPaying((decimal?)balance, minimum).Should().Be(expected);
}
