namespace Ewan.Application.Orders;

/// <summary>An order's money, as Laravel computes it.</summary>
public sealed record OrderTotals(decimal ItemsTotal, decimal Discount, decimal Shipping, decimal VatPercentage, decimal VatPrice, decimal Total);

/// <summary>
/// Laravel's order money rules (origin/release <c>app/Traits/OrderOperation.php</c>): VAT and commission are percentages
/// of the items subtotal (before the coupon); <c>total = max(items − coupon, 0) + shipping + vat</c>. Amounts are
/// stored with two decimals, rounded half away from zero (MySQL decimal rounding).
/// </summary>
public static class OrderMath
{
    public static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    public static OrderTotals Totals(decimal itemsTotal, decimal discount, decimal shipping, decimal vatPercentage)
    {
        var vat = Round(vatPercentage * itemsTotal / 100m);
        return new OrderTotals(itemsTotal, discount, shipping, vatPercentage, vat, Math.Max(itemsTotal - discount, 0m) + shipping + vat);
    }

    /// <summary>
    /// <paramref name="value"/> − <paramref name="amount"/> without a negative zero: .NET decimal subtraction of equal values of different scale
    /// (150.50 − 150.5) yields −0, which prints as PHP's <c>-0</c>; PHP's float subtraction yields 0 (the S-049 golden caught it).
    /// </summary>
    public static decimal Less(decimal value, decimal amount)
    {
        var result = value - amount;
        return result == 0 ? 0m : result;
    }

    /// <summary>Ewan's commission on a delivered order (R-01 §8.6: on the items total; coupons are Ewan-funded).</summary>
    public static decimal Commission(decimal itemsTotal, decimal appPercentage) => Round(appPercentage * itemsTotal / 100m);
}
