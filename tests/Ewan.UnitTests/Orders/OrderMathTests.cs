using Ewan.Application.Orders;

namespace Ewan.UnitTests.Orders;

/// <summary>R-02: Laravel's order money rules (origin/release app/Traits/OrderOperation.php).</summary>
[Trait("Category", "R02")]
public sealed class OrderMathTests
{
    [Fact]
    public void Vat_is_a_percentage_of_the_items_before_the_coupon()
    {
        var totals = OrderMath.Totals(itemsTotal: 200m, discount: 50m, shipping: 18.75m, vatPercentage: 15m);

        totals.VatPrice.Should().Be(30m);
        totals.Total.Should().Be(150m + 18.75m + 30m);
    }

    [Fact]
    public void A_coupon_larger_than_the_items_leaves_shipping_and_vat()
    {
        var totals = OrderMath.Totals(itemsTotal: 40m, discount: 60m, shipping: 10m, vatPercentage: 15m);

        totals.Total.Should().Be(0m + 10m + 6m);
    }

    [Fact]
    public void Money_rounds_half_away_from_zero_to_two_places()
    {
        OrderMath.Totals(itemsTotal: 10.10m, discount: 0m, shipping: 0m, vatPercentage: 15m).VatPrice.Should().Be(1.52m);
        OrderMath.Commission(itemsTotal: 33.30m, appPercentage: 15m).Should().Be(5m);
        OrderMath.Commission(itemsTotal: 0.30m, appPercentage: 5m).Should().Be(0.02m);
    }

    [Fact]
    public void Totals_keep_their_inputs()
    {
        var totals = OrderMath.Totals(itemsTotal: 1m, discount: 2m, shipping: 3m, vatPercentage: 4m);

        totals.Should().BeEquivalentTo(new { ItemsTotal = 1m, Discount = 2m, Shipping = 3m, VatPercentage = 4m });
    }
}
