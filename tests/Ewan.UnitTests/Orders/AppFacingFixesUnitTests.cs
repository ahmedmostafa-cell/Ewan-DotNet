using System.Globalization;
using Ewan.Application.Features.Home;
using Ewan.Application.Orders;
using Ewan.Application.SideEffects;

namespace Ewan.UnitTests.Orders;

/// <summary>Q-06: the VAT given back on a return (Q04-N2), a push's notification keys (QC F119) and today's earnings period (DEC-S053-2).</summary>
[Trait("Category", "Q06")]
public sealed class AppFacingFixesUnitTests
{
    [Fact]
    public void Q04_N2_a_return_gives_back_the_vat_charged_on_the_line()
    {
        OrderMath.ReturnCredit(20m, 40m, 0m, 15m).Should().Be(23m, "20 plus its 15% VAT");
        OrderMath.ReturnCredit(20m, 40m, 4m, 15m).Should().Be(21m, "20 − 4 × 20/40 = 18, plus VAT on the price before the coupon (3)");
        OrderMath.ReturnCredit(10m, 30m, 10m, 15m).Should().Be(8.17m, "6.67 + 1.50");
        OrderMath.ReturnCredit(40m, 40m, 60m, 15m).Should().Be(6m, "a coupon past the items leaves the VAT only");
        OrderMath.ReturnCredit(0.03m, 1m, 0m, 15m).ToString(CultureInfo.InvariantCulture).Should().Be("0.03", "VAT rounds to 0.00 and is not added");
    }

    [Fact]
    public void F119_push_data_carries_the_keys_it_is_given_as_strings()
    {
        PushData.Of("provider", "preparing", 42).Should().BeEquivalentTo(new Dictionary<string, string>
        {
            ["notify_type"] = "provider",
            ["notify_status"] = "preparing",
            ["notify_id"] = "42",
        });
        PushData.Of("management").Should().BeEquivalentTo(new Dictionary<string, string> { ["notify_type"] = "management" });
    }

    [Fact]
    public void DEC_S053_2_today_is_the_riyadh_day_in_utc()
    {
        var (from, to) = LaravelPeriods.Today(new DateTime(2026, 12, 10, 1, 30, 0, DateTimeKind.Unspecified));

        (from, to).Should().Be((new DateTime(2026, 12, 9, 21, 0, 0), new DateTime(2026, 12, 10, 21, 0, 0)), "Riyadh is UTC+3");
    }
}
