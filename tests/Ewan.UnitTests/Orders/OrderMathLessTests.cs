using Ewan.Application.Orders;

namespace Ewan.UnitTests.Orders;

/// <summary>S-049: balances before a credit never print PHP's <c>-0</c>.</summary>
[Trait("Category", "S049")]
public sealed class OrderMathLessTests
{
    [Fact]
    public void Equal_values_of_different_scale_give_a_positive_zero()
    {
        // The raw subtraction is a negative zero; the helper is not.
        double.IsNegative((double)(150.50m - 150.5m)).Should().BeTrue();
        double.IsNegative((double)OrderMath.Less(150.50m, 150.5m)).Should().BeFalse();
        OrderMath.Less(200m, 50.25m).Should().Be(149.75m);
    }
}
