using Ewan.Application.Features.Auth;
using Ewan.Application.Validation;

namespace Ewan.UnitTests.Features;

/// <summary>S-026: the auth FormRequests' input rewrites and the PHP/MySQL equality the controllers rely on.</summary>
[Trait("Category", "S026")]
public sealed class ClientAuthInputTests
{
    [Fact]
    public void Filter_mobile_converts_arabic_and_persian_digits_then_drops_one_leading_zero()
    {
        ClientAuthInput.FilterMobile("٠٥١٢٣٤٥٦٧٨").Should().Be("512345678");
        ClientAuthInput.FilterMobile("۰۰۵۱۲").Should().Be("0512", "only one leading zero goes");
        ClientAuthInput.FilterMobile("512").Should().Be("512");
    }

    [Fact]
    public void Normalise_phone_skips_absent_and_falsy_values()
    {
        var overlay = new Dictionary<string, object?>();
        ClientAuthInput.NormalisePhone(overlay, new Data(new() { ["phone"] = "0512", ["zero"] = "0" }), "phone");
        ClientAuthInput.NormalisePhone(overlay, new Data(new() { ["zero"] = "0" }), "zero");
        ClientAuthInput.NormalisePhone(overlay, new Data([]), "old_phone");

        overlay.Should().Equal(new Dictionary<string, object?> { ["phone"] = "512" });
    }

    [Fact]
    public void Country_id_parses_like_a_mysql_key()
    {
        ClientAuthInput.CountryId(" 7 ").Should().Be(7);
        ClientAuthInput.CountryId(7L).Should().Be(7);
        ClientAuthInput.CountryId("7a").Should().BeNull();
        ClientAuthInput.CountryId(null).Should().BeNull();
    }

    [Fact]
    public void Loose_equals_is_php_8_string_comparison()
    {
        ClientAuthInput.LooseEquals("1111", "1111.0").Should().BeTrue("numeric strings compare as numbers");
        ClientAuthInput.LooseEquals("abc", "abc").Should().BeTrue();
        ClientAuthInput.LooseEquals("abc", "ABC").Should().BeFalse();
        ClientAuthInput.LooseEquals("1111", "1111a").Should().BeFalse();
        ClientAuthInput.LooseEquals(null, "1111").Should().BeFalse();
        ClientAuthInput.LooseEquals("abc", "1111").Should().BeFalse();
        ClientAuthInput.LooseEquals("1111", "1112").Should().BeFalse();
    }

    [Fact]
    public void Sql_equals_compares_strings_by_collation_and_numbers_numerically()
    {
        ClientAuthInput.SqlEquals("Ab1", "aB1").Should().BeTrue("utf8mb4_unicode_ci");
        ClientAuthInput.SqlEquals("1111", 1111L).Should().BeTrue();
        ClientAuthInput.SqlEquals("01111", 1111L).Should().BeTrue();
        ClientAuthInput.SqlEquals("abc", 1111L).Should().BeFalse();
        ClientAuthInput.SqlEquals("1111", null).Should().BeFalse();
        ClientAuthInput.SqlEquals(null, "1111").Should().BeFalse();
        ClientAuthInput.SqlEquals("1111", true).Should().BeFalse("a JSON true is not a number");
        ClientAuthInput.SqlEquals("1112", 1111L).Should().BeFalse();
    }

    [Fact]
    public void Overlay_wins_over_the_request_and_delegates_the_rest()
    {
        var data = new OverlayValidationData(new Data(new() { ["phone"] = "0512", ["full_name"] = "A" }), new Dictionary<string, object?> { ["phone"] = "512", ["phone_code"] = null });

        (data.Value("phone"), data.Value("full_name"), data.Has("phone_code"), data.Has("full_name"), data.Has("email")).Should().Be(("512", "A", true, true, false));
        data.Expand("x.*").Should().BeEmpty();
    }

    private sealed class Data(Dictionary<string, object?> values) : IValidationData
    {
        public bool Has(string path) => values.ContainsKey(path);

        public object? Value(string path) => values.GetValueOrDefault(path);

        public IReadOnlyList<string> Expand(string pattern) => [];
    }
}
