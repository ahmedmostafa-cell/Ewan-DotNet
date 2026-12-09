using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Microsoft.AspNetCore.Http;

namespace Ewan.UnitTests.Compat;

/// <summary>Spec S-007: edge paths of the response side (encoder types, builders, result, paginator, dates).</summary>
[Trait("Category", "S007")]
public sealed class CompatOutputTests
{
    [Fact]
    public void Encoder_handles_every_supported_type_and_rejects_others()
    {
        PhpJson.Serialize(new object?[] { 1, (short)2, (byte)3, (sbyte)-4, (ushort)5, 6u, ulong.MaxValue, 1.5f, 2.25m, -0.0, "\u0001" })
            .Should().Be("[1,2,3,-4,5,6,18446744073709551615,1.5,2.25,-0,\"\\u0001\"]");
        PhpJson.Serialize(Php.List([Php.Obj(("a", 1L))])).Should().Be("[{\"a\":1}]");
        PhpJson.Serialize("\b\f\r~").Should().Be(@"""\b\f\r~""");
        FluentActions.Invoking(() => PhpJson.Serialize(new object())).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => PhpJson.Serialize(double.NaN)).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => PhpJson.Serialize(double.PositiveInfinity)).Should().Throw<NotSupportedException>();
    }

    [Theory]
    [InlineData(0.5, "0.5")]
    [InlineData(-0.001, "-0.001")]
    [InlineData(123.0, "123")]
    [InlineData(-1.5e20, "-1.5e+20")]
    [InlineData(2.5e-9, "2.5e-9")]
    public void Float_formatting_follows_php(double value, string expected) => PhpJson.FormatFloat(value).Should().Be(expected);

    [Fact]
    public void Builders_reject_null()
    {
        FluentActions.Invoking(() => Php.Obj(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Php.List(null!)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public async Task Json_result_writes_status_content_type_and_php_bytes()
    {
        var context = new DefaultHttpContext { Response = { Body = new MemoryStream() } };
        var result = new PhpJsonResult(Php.Obj(("message", "a/b")), StatusCodes.Status422UnprocessableEntity);

        await result.ExecuteAsync(context);

        context.Response.StatusCode.Should().Be(422);
        context.Response.ContentType.Should().Be("application/json");
        context.Response.Body.Position = 0;
        (await new StreamReader(context.Response.Body).ReadToEndAsync(TestContext.Current.CancellationToken)).Should().Be("{\"message\":\"a\\/b\"}");
        new PhpJsonResult(null).StatusCode.Should().Be(200);
        await FluentActions.Awaiting(() => result.ExecuteAsync(null!)).Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public void Paginator_defaults_unknown_locales_to_english_and_omits_missing_additional()
    {
        var page = LaravelPaginator.ResourceCollection([Php.Obj(("id", 1L))], 1, 15, 1, new PageUrl("http://ewan.test/x", new()), "fr");

        PhpJson.Serialize(page).Should().Contain("&laquo; Previous").And.EndWith("\"total\":1}}");
        FluentActions.Invoking(() => LaravelPaginator.ResourceCollection(null!, 0, 1, 1, new PageUrl("p", new()), "en")).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => LaravelPaginator.ResourceCollection([], 0, 1, 1, null!, "en")).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Date_tokens_cover_twelve_hour_and_unpadded_forms()
    {
        var midnight = new DateTime(2026, 1, 2, 0, 5, 9);
        var afternoon = new DateTime(2026, 11, 12, 13, 5, 9);

        LaravelDates.Format(midnight, "h g G j n a A M").Should().Be("12 12 0 2 1 am AM Jan");
        LaravelDates.Format(afternoon, "h g G j n a A M").Should().Be("01 1 13 12 11 pm PM Nov");
        LaravelDates.Format(afternoon, "Y-m-d H:i:s (x)").Should().Be("2026-11-12 13:05:09 (x)");
        FluentActions.Invoking(() => LaravelDates.Format(midnight, null!)).Should().Throw<ArgumentNullException>();
    }

    public static TheoryData<string, string, string, string> CalendarCases => new(
        System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(Ewan.UnitTests.Infrastructure.RepoPaths.Root, "tests", "Ewan.UnitTests", "Compat", "response-parity.expected.json")))!
            ["calendarDiffs"]!.AsArray().Select(c => ((string)c!["from"]!, (string)c["now"]!, (string)c["locale"]!, (string)c["text"]!)));

    [Theory]
    [MemberData(nameof(CalendarCases))]
    public void Calendar_diff_borrows_days_and_months_like_php(string from, string now, string locale, string expected) =>
        LaravelDates.DiffForHumans(DateTime.Parse(from, System.Globalization.CultureInfo.InvariantCulture), DateTime.Parse(now, System.Globalization.CultureInfo.InvariantCulture), locale)
            .Should().Be(expected);
}
