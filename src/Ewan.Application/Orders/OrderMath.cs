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

    /// <summary>
    /// Shipping is free with a <c>free_shipping</c> coupon, or when the items subtotal reaches the
    /// <c>total_product_for_discount_shipping</c> threshold (0 = no threshold). Laravel's cart rule (<c>Traits/Cart.php</c>
    /// <c>calculationItemsPrice</c>); Q-04 (QC F125) applies the same rule at checkout, which Laravel's <c>addProduct</c> never did.
    /// </summary>
    public static bool FreeShipping(bool freeShippingCoupon, decimal threshold, decimal itemsSubtotal) =>
        freeShippingCoupon || (threshold != 0 && itemsSubtotal >= threshold);

    /// <summary>
    /// What an accepted return line gives back (Q-04, escalation E3): what the client paid for it — its price less its share
    /// of the order's coupon discount, the share proportional to the line's part of the order's items — never below zero.
    /// The discount counts at most the items total (the order's total floors <c>items − discount</c> at zero). Laravel
    /// credited the coupon <em>percentage</em> of the price (a 10% coupon gave back 10%). Q-06 (Q04-N2): plus the VAT charged on
    /// the line, the order's VAT percentage of its price (VAT is charged on the items before the coupon); shipping is not given back.
    /// </summary>
    public static decimal ReturnCredit(decimal returnedPrice, decimal orderItemsTotal, decimal orderDiscount, decimal vatPercentage)
    {
        var paid = orderDiscount <= 0 || orderItemsTotal <= 0
            ? returnedPrice
            : Math.Max(Less(returnedPrice, Round(Math.Min(orderDiscount, orderItemsTotal) * returnedPrice / orderItemsTotal)), 0m);
        var vat = Round(vatPercentage * returnedPrice / 100m);

        // Added only when there is some: 0 + 0.00 would print "0.00" where the credit printed "0".
        return vat == 0 ? paid : paid + vat;
    }
}
