using Ewan.Application.Features.Common;

namespace Ewan.UnitTests.Features;

/// <summary>PHP's <c>(string)</c> and truthiness of request values (shared by the Phase P features).</summary>
[Trait("Category", "S020")]
public sealed class PhpInputTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData(false, "")]
    [InlineData(true, "1")]
    [InlineData(12L, "12")]
    [InlineData(2.5, "2.5")]
    [InlineData("x", "x")]
    public void Text_is_phps_string_conversion(object? value, string expected) => PhpInput.Text(value).Should().Be(expected);

    [Theory]
    [InlineData("0", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData(false, false)]
    [InlineData("00", true)]
    [InlineData(true, true)]
    public void Truthy_follows_php(object? value, bool expected) => PhpInput.Truthy(value).Should().Be(expected);

    [Theory]
    [Trait("Category", "S028")]
    [InlineData("512345678", 512345678L)]
    [InlineData(" 1e3 ", 1000L)]
    [InlineData("12abc", 12L)]
    [InlineData("  -7x", -7L)]
    [InlineData("abc", 0L)]
    [InlineData("", 0L)]
    [InlineData(null, 0L)]
    [InlineData(42L, 42L)]
    [InlineData(3.9, 3L)]
    public void IntVal_follows_php8(object? value, long expected) => PhpInput.IntVal(value).Should().Be(expected);
}
