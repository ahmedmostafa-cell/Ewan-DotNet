using System.Collections.Specialized;
using Ewan.Application.Features.Sliders;

namespace Ewan.UnitTests.Features;

/// <summary>S-021: the <c>product_ids</c> json cast — PHP <c>json_encode</c> of the request value and the ids read back.</summary>
[Trait("Category", "S021")]
public sealed class SliderJsonTests
{
    [Theory]
    [InlineData(null, "null")]
    [InlineData(true, "true")]
    [InlineData(7L, "7")]
    [InlineData(2.0, "2.0")]
    [InlineData(1.5, "1.5")]
    [InlineData(1e20, "1E+20")]
    [InlineData("x", "\"x\"")]
    public void Scalars_keep_their_json_type(object? value, string expected) => SliderJson.Encode(value).Should().Be(expected);

    [Fact]
    public void Arrays_with_list_keys_are_lists_and_others_objects()
    {
        SliderJson.Encode(Map(("0", "2"), ("1", 3L))).Should().Be("[\"2\",3]");
        SliderJson.Encode(Map(("1", "2"))).Should().Be("{\"1\":\"2\"}");
        SliderJson.Encode(Map(("a", Map(("0", true))))).Should().Be("{\"a\":[true]}");
        SliderJson.Encode(Map()).Should().Be("[]");
    }

    [Theory]
    [InlineData(null, new long[0])]
    [InlineData("[\"2\",3,\"4x\",1.5,true,false,null]", new long[] { 2, 3, 4, -1, 1, 0, 0 })]
    [InlineData("{\"a\":2,\"b\":\"5\"}", new long[] { 2, 5 })]
    [InlineData("\"9\"", new long[] { 9 })]
    public void Ids_read_back_as_mysql_compares_them(string? json, long[] expected) => SliderJson.Ids(json).Should().Equal(expected);

    [Fact]
    public void A_locale_without_a_translation_reads_as_empty()
    {
        var slider = new DashboardSlider(1, "category", null, null, "[1]", true, 1, DateTime.UnixEpoch, new Dictionary<string, DashboardSliderText>());

        slider.Text("ar").Should().Be(new DashboardSliderText(null, null, null, null));
        slider.ProductIds().Should().Equal(1);
    }

    private static OrderedDictionary Map(params (string Key, object? Value)[] entries)
    {
        var map = new OrderedDictionary();
        foreach (var (key, value) in entries)
        {
            map.Add(key, value);
        }

        return map;
    }
}
