using Ewan.Application.Features.Wallets;
using Ewan.Application.Orders;

namespace Ewan.UnitTests.Orders;

/// <summary>
/// Q-04 money math: one free-shipping rule for cart and checkout (QC F125) and what an accepted return line gives back with a
/// coupon on the order (escalation E3), with worked examples.
/// </summary>
[Trait("Category", "Q04")]
public sealed class MoneyCorrectnessTests
{
    private static readonly decimal[] Lines = [60m, 40m, 20m];

    [Theory]
    [InlineData(false, 0, 1000, false)] // no coupon, no threshold: shipping is charged
    [InlineData(true, 0, 10, true)] // a free_shipping coupon
    [InlineData(false, 300, 300, true)] // the subtotal reaches the threshold exactly
    [InlineData(false, 300, 299.99, false)] // one cent short
    [InlineData(false, 300, 450, true)]
    [InlineData(true, 300, 10, true)]
    public void Shipping_is_free_with_the_coupon_or_from_the_threshold(bool coupon, double threshold, double subtotal, bool free) =>
        OrderMath.FreeShipping(coupon, (decimal)threshold, (decimal)subtotal).Should().Be(free);

    [Fact]
    public void A_line_without_a_coupon_gives_back_its_price() =>
        OrderMath.ReturnCredit(returnedPrice: 50m, orderItemsTotal: 200m, orderDiscount: 0m, vatPercentage: 0m).Should().Be(50m);

    [Fact]
    public void A_percentage_coupon_gives_back_the_price_less_the_lines_share_of_the_discount()
    {
        // Items 200, a 10% coupon = 20 off. Returning a 50 line: 50 − 20 × 50/200 = 45 (Laravel gave back 10% of 50 = 5).
        OrderMath.ReturnCredit(50m, 200m, 20m, 0m).Should().Be(45m);

        // The whole order back: exactly what the items cost after the coupon.
        OrderMath.ReturnCredit(200m, 200m, 20m, 0m).Should().Be(180m);
    }

    [Fact]
    public void A_value_coupon_is_shared_by_the_lines_in_proportion_to_their_price()
    {
        // Items 120 (60 + 40 + 20), 30 off: the shares are 15, 10, 5 and the three lines give back 45 + 30 + 15 = 90 = 120 − 30.
        var credits = Lines.Select(price => OrderMath.ReturnCredit(price, 120m, 30m, 0m)).ToList();

        credits.Should().Equal(45m, 30m, 15m);
        credits.Sum().Should().Be(90m);
    }

    [Fact]
    public void Shares_round_to_the_cent_half_away_from_zero()
    {
        // Items 30 (three lines of 10), 10 off: each share is 3.333… → 3.33, so each line gives back 6.67.
        OrderMath.ReturnCredit(10m, 30m, 10m, 0m).Should().Be(6.67m);

        // 0.125 rounds up to 0.13: 1 − 0.13 = 0.87.
        OrderMath.ReturnCredit(1m, 8m, 1m, 0m).Should().Be(0.87m);
    }

    [Fact]
    public void A_coupon_larger_than_the_items_gives_back_nothing_and_never_less_than_nothing()
    {
        // Items 40 with 60 off: the client paid 0 for the items (the order floors them at zero), so a return gives back 0.
        OrderMath.ReturnCredit(40m, 40m, 60m, 0m).Should().Be(0m);
        OrderMath.ReturnCredit(10m, 40m, 60m, 0m).Should().Be(0m);
    }

    [Fact]
    public void A_free_order_gives_back_its_price_unchanged()
    {
        OrderMath.ReturnCredit(0m, 0m, 5m, 0m).Should().Be(0m);
        OrderMath.ReturnCredit(12.5m, 100m, -1m, 0m).Should().Be(12.5m, "a negative discount is not a discount");
    }

    [Fact]
    public void An_equal_share_leaves_a_plain_zero()
    {
        // 150.50 − 150.5 is −0 in .NET decimals; the credit prints 0.
        OrderMath.ReturnCredit(150.50m, 150.5m, 150.5m, 0m).ToString(System.Globalization.CultureInfo.InvariantCulture).Should().Be("0");
    }

    [Theory]
    [InlineData("150", 150.0)]
    [InlineData(" 99.5 ", 99.5)]
    [InlineData(150L, 150.0)]
    [InlineData(12.25, 12.25)]
    public void A_top_up_claim_reads_any_number_the_numeric_rule_accepts(object value, double expected) =>
        WalletHandlers.Claimed(value).Should().Be((decimal)expected);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData(null)]
    public void A_top_up_claim_that_is_not_a_number_is_none(object? value) =>
        WalletHandlers.Claimed(value).Should().BeNull("PHP is_numeric refuses booleans, words and nothing");
}
