using System.Text.Json.Nodes;
using Ewan.Application.Errors;
using Ewan.Application.Localization;
using Ewan.Application.Validation;

namespace Ewan.UnitTests.Localization;

/// <summary>Spec S-008: translator, PHP string helpers, request locale and validation-message edge paths.</summary>
[Trait("Category", "S008")]
public sealed class LocalizationTests
{
    private static readonly LaravelTranslator T = LaravelTranslator.Default;

    [Fact]
    public void Translator_falls_back_to_english_then_to_the_key()
    {
        T.Get("validation.required", "ar").Should().Be(":attribute مطلوب.");
        T.Get("validation.required", "fr").Should().Be("The :attribute field is required.");
        T.Get("validation.required", "").Should().Be("The :attribute field is required.");
        T.Get("dashboard.messages.send_successfully", "en").Should().Be("dashboard.messages.send_successfully");
        T.Get("no_group.key", "ar").Should().Be("no_group.key");
        T.Get("validation", "ar").Should().Be("validation", "an array line is not a string");
        T.GetNode("validation.attributes", "ar").Should().BeOfType<JsonObject>();
        T.GetNode("pagination", "ar").Should().BeOfType<JsonObject>();
        T.GetNode("dashboard.months.0", "ar").Should().BeAssignableTo<JsonValue>();
    }

    [Fact]
    public void Translator_replaces_like_strtr_with_case_variants()
    {
        var t = Translator(new JsonObject { ["g"] = new JsonObject { ["line"] = ":name/:Name/:NAME/:names/:n" } });

        t.Get("g.line", "ar", new Dictionary<string, string> { ["name"] = "sara", ["n"] = "x" }).Should().Be("sara/Sara/SARA/saras/x");
        t.Get("g.missing :name", "ar", new Dictionary<string, string> { ["name"] = "k" }).Should().Be("g.missing k");
        t.Get("g.line", "ar", new Dictionary<string, string>()).Should().Be(":name/:Name/:NAME/:names/:n");
    }

    [Fact]
    public void Translator_skips_empty_arrays_and_reads_lists()
    {
        var t = Translator(new JsonObject { ["g"] = new JsonObject { ["empty"] = new JsonObject(), ["list"] = new JsonArray("a", "b"), ["emptyList"] = new JsonArray() } });

        t.GetNode("g.empty", "ar").Should().BeNull();
        t.GetNode("g.emptyList", "ar").Should().BeNull();
        t.Get("g.list.1", "ar").Should().Be("b");
        t.Get("g.list.5", "ar").Should().Be("g.list.5");
        t.Get("g.list.x", "ar").Should().Be("g.list.x");
        t.Get("g.empty.deeper", "ar").Should().Be("g.empty.deeper");
        FluentActions.Invoking(() => new LaravelTranslator(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => t.GetNode(null!, "ar")).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => t.GetNode("k", null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => LaravelTranslator.ArrGet(null, null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => LaravelTranslator.LoadEmbedded("xx")).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Arr_get_prefers_a_literal_dotted_key()
    {
        var node = new JsonObject { ["a.b"] = "literal", ["a"] = new JsonObject { ["b"] = "nested" }, ["x"] = "leaf" };

        LaravelTranslator.ArrGet(node, "a.b")!.GetValue<string>().Should().Be("literal");
        LaravelTranslator.ArrGet(node, "x.y").Should().BeNull();
        LaravelTranslator.ArrGet(node, "none").Should().BeNull();
    }

    [Theory]
    [InlineData("someFieldName", "some_field_name")]
    [InlineData("already", "already")]
    [InlineData("items.0.unknown_x", "items.0.unknown_x")]
    [InlineData("Hello World", "hello_world")]
    [InlineData("ABC", "a_b_c")]
    [InlineData("", "")]
    public void Snake_follows_str_snake(string input, string expected) => LaravelStr.Snake(input).Should().Be(expected);

    [Theory]
    [InlineData("required_if", "RequiredIf")]
    [InlineData(" digits-between ", "DigitsBetween")]
    [InlineData("int", "Integer")]
    [InlineData("bool", "Boolean")]
    [InlineData("max", "Max")]
    public void Studly_rule_follows_the_rule_parser(string input, string expected) => LaravelStr.StudlyRule(input).Should().Be(expected);

    [Fact]
    public void String_helpers_follow_php()
    {
        LaravelStr.UcFirst("").Should().Be("");
        LaravelStr.UcFirst("abc").Should().Be("Abc");
        LaravelStr.UcFirst("\U0001F600x").Should().Be("\U0001F600x");
        LaravelStr.Upper("phone code").Should().Be("PHONE CODE");
        LaravelStr.Strtr("aab:a:ab", new Dictionary<string, string> { [":a"] = ":ab", [":ab"] = "X", [""] = "never" }).Should().Be("aab:abX");
        FluentActions.Invoking(() => LaravelStr.Snake(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => LaravelStr.StudlyRule(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => LaravelStr.UcFirst(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => LaravelStr.Strtr(null!, new Dictionary<string, string>())).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => LaravelStr.Strtr("", null!)).Should().Throw<ArgumentNullException>();
    }

    [Theory]
    [InlineData(3.0, "3")]
    [InlineData(2.5, "2.5")]
    [InlineData(-0.0, "-0")]
    [InlineData(1e20, "1.0E+20")]
    [InlineData(1e15, "1.0E+15")]
    [InlineData(0.00001, "1.0E-5")]
    [InlineData(1.5e-7, "1.5E-7")]
    [InlineData(0.30000000000000004, "0.3")]
    [InlineData(1234567.891, "1234567.891")]
    [InlineData(1e14, "1.0E+14")]
    [InlineData(99999999999999.0, "99999999999999")]
    public void Floats_convert_with_php_precision_14(double value, string expected) => LaravelStr.PhpString(value).Should().Be(expected);

    [Fact]
    public void Scalars_convert_like_php_and_arrays_fail()
    {
        LaravelStr.PhpString(null).Should().Be("");
        LaravelStr.PhpString(true).Should().Be("1");
        LaravelStr.PhpString(false).Should().Be("");
        LaravelStr.PhpString(42L).Should().Be("42");
        LaravelStr.PhpString(2.5f).Should().Be("2.5");
        LaravelStr.PhpString(2.25m).Should().Be("2.25");
        LaravelStr.PhpString("s").Should().Be("s");
        FluentActions.Invoking(() => LaravelStr.PhpString(new List<object>())).Should().Throw<InvalidOperationException>().WithMessage("Array to string conversion");
    }

    [Theory]
    [InlineData("12", true)]
    [InlineData(" 12 ", true)]
    [InlineData("-1.5e3", true)]
    [InlineData(".5", true)]
    [InlineData("5.", true)]
    [InlineData("abc", false)]
    [InlineData("", false)]
    [InlineData("1e", false)]
    public void Numeric_strings_follow_is_numeric(string text, bool expected) => LaravelStr.IsNumeric(text).Should().Be(expected);

    [Fact]
    public void Numeric_values_follow_is_numeric()
    {
        LaravelStr.IsNumeric(5L).Should().BeTrue();
        LaravelStr.IsNumeric(5).Should().BeTrue();
        LaravelStr.IsNumeric(2.5).Should().BeTrue();
        LaravelStr.IsNumeric(2.5f).Should().BeTrue();
        LaravelStr.IsNumeric(2.5m).Should().BeTrue();
        LaravelStr.IsNumeric(true).Should().BeFalse();
        LaravelStr.IsNumeric(null).Should().BeFalse();
    }

    [Theory]
    [InlineData(null, "ar")]
    [InlineData("", "ar")]
    [InlineData("0", "ar")]
    [InlineData("en", "en")]
    [InlineData("en-US,en;q=0.9", "en-US,en;q=0.9")]
    public void Request_locale_follows_raw_accept_language(string? header, string expected) =>
        RequestLocale.FromAcceptLanguage(header).Should().Be(expected);

    [Fact]
    public void Exceptions_carry_what_the_handler_renders()
    {
        new HttpStatusException(429).StatusCode.Should().Be(429);
        new ModelNotFoundException().Message.Should().Be("No query results for model.");
        new UnauthenticatedException().Message.Should().Be("Unauthenticated.");
        new LaravelValidationException([new("a", ["m"])]).Errors.Should().ContainSingle();
        FluentActions.Invoking(() => new LaravelValidationException(null!)).Should().Throw<ArgumentNullException>();
        new RequestLocale().Value.Should().Be("ar");
    }

    [Theory]
    [InlineData("AcceptedIf", "o=:other v=:value", "o=kind v=admin")]
    [InlineData("DeclinedIf", "o=:other v=:value", "o=kind v=admin")]
    [InlineData("ProhibitedIf", "o=:other v=:value", "o=kind v=admin")]
    [InlineData("ProhibitedUnless", "o=:other v=:values", "o=kind v=admin, b")]
    [InlineData("Prohibits", "o=:other", "o=kind / some field")]
    [InlineData("RequiredArrayKeys", "v=:values", "v=kind, some_field")]
    [InlineData("MultipleOf", "v=:value", "v=kind")]
    [InlineData("InArray", "o=:other", "o=kind")]
    [InlineData("Different", "o=:other", "o=kind")]
    [InlineData("DateEquals", "d=:date", "d=kind")]
    [InlineData("BeforeOrEqual", "d=:date", "d=kind")]
    [InlineData("Uuid", "plain :attribute", "plain field")]
    public void Every_replacer_follows_laravel(string rule, string message, string expected)
    {
        var parameters = rule is "Prohibits" or "RequiredArrayKeys" ? ["kind", "some_field"] : rule is "ProhibitedUnless" ? new[] { "kind", "admin", "b" } : ["kind", "admin"];
        var formatter = Formatter(new Dictionary<string, object?> { ["kind"] = "admin" }, messages: new Dictionary<string, object> { [LaravelStr.Snake(rule)] = message });

        formatter.Format("field", rule, parameters).Should().Be(expected);
    }

    [Fact]
    public void Edge_paths_follow_laravel()
    {
        var data = new Dictionary<string, object?> { ["n"] = 5L, ["f"] = new FakeFile(1536), ["g"] = new FakeFile(2048), ["s"] = "abc", ["b"] = true };
        var f = Formatter(data, new Dictionary<string, string> { ["x"] = "string", ["y"] = "numeric" },
            new Dictionary<string, object> { ["gt"] = ":value", ["digits"] = ":digits", ["mx"] = new Dictionary<string, string> { ["string"] = "s" } });

        f.Format("x", "Gt", ["f"]).Should().Be("1.5", "a non-whole KB size");
        f.Format("x", "Gt", ["g"]).Should().Be("2");
        f.Format("x", "Gt", ["n"]).Should().Be("1", "a number without a numeric rule is measured as a string");
        f.Format("x", "Gt", ["b"]).Should().Be("1");
        f.Format("unruled", "Gt", ["s"]).Should().Be("3");
        f.Format("y", "Gt", ["n"]).Should().Be("5");
        f.Format("unruled", "Gt", ["n"]).Should().Be("1");
        FluentActions.Invoking(() => f.Format("x", "Digits", [])).Should().Throw<InvalidOperationException>().WithMessage("Undefined array key 0");
        Formatter([], messages: new Dictionary<string, object> { ["multiple_of"] = "[:value]", ["between"] = ":min-:max", ["dimensions"] = ":ratio|:min_width" })
            .Format("x", "MultipleOf", []).Should().Be("[]");
        Formatter([], messages: new Dictionary<string, object> { ["between"] = ":min-:max" }).Format("x", "Between", ["1"]).Should().Be("1-");
        Formatter([], messages: new Dictionary<string, object> { ["dimensions"] = ":ratio|:min_width" }).Format("x", "Dimensions", ["ratio", "min_width=5"]).Should().Be("|5");
        Formatter(new Dictionary<string, object?> { ["items.0.q"] = "abc" }, new Dictionary<string, string> { ["items.*.q"] = "numeric|max" })
            .Format("items.0.q", "Max", ["3"]).Should().Be("The items.0.q must not be greater than 3.");
        FluentActions.Invoking(() => f.Format(null!, "R", [])).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => f.Format("x", null!, [])).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => f.Format("x", "R", null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new LaravelValidationMessages(null!)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Inline_array_messages_only_apply_to_size_rules()
    {
        var f = Formatter([], messages: new Dictionary<string, object> { ["required"] = new Dictionary<string, string> { ["string"] = "s" } });

        FluentActions.Invoking(() => f.Format("x", "Required", [])).Should().Throw<InvalidOperationException>().WithMessage("Array to string conversion");
        FluentActions.Invoking(() => Formatter([], messages: new Dictionary<string, object> { ["required"] = 5 }).Format("x", "Required", []))
            .Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Custom_lang_lines_values_and_wildcards_follow_laravel()
    {
        var lang = new JsonObject
        {
            ["validation"] = new JsonObject
            {
                ["required"] = "req :attribute",
                ["in"] = ":attribute in :values",
                ["custom"] = new JsonObject
                {
                    ["code"] = new JsonObject { ["required"] = "exact custom" },
                    ["items.*.id"] = new JsonObject { ["required"] = "wild custom" },
                    ["nested"] = new JsonObject { ["deep"] = new JsonObject { ["required"] = "deep custom" }, ["empty"] = new JsonObject() },
                    ["lit.key"] = new JsonObject { ["required"] = "literal custom" },
                },
                ["values"] = new JsonObject { ["type"] = new JsonObject { ["admin"] = "Administrator" } },
                ["attributes"] = new JsonObject { ["zero"] = "0", ["blank"] = "" },
            },
        };
        var f = new LaravelValidationMessages(
            new ValidationScope("ar", _ => "admin", new Dictionary<string, string> { ["items.*.id"] = "required" }), Translator(lang));

        f.Format("code", "Required", []).Should().Be("exact custom");
        f.Format("items.3.id", "Required", []).Should().Be("wild custom");
        f.Format("nested.deep", "Required", []).Should().Be("deep custom");
        f.Format("lit.key", "Required", []).Should().Be("literal custom");
        f.Format("type", "In", ["admin"]).Should().Be("type in Administrator");
        f.Format("zero", "Required", []).Should().Be("req zero", "a falsy attribute line is skipped");
        f.Format("blank", "Required", []).Should().Be("req blank");
        new LaravelValidationMessages(new ValidationScope("ar", _ => null, new Dictionary<string, string>()), Translator(new JsonObject()))
            .Format("a", "Required", []).Should().Be("validation.required");
    }

    private static LaravelValidationMessages Formatter(
        Dictionary<string, object?> data,
        Dictionary<string, string>? rules = null,
        Dictionary<string, object>? messages = null) =>
        new(new ValidationScope("en", path => data.GetValueOrDefault(path), rules ?? [], messages));

    private static LaravelTranslator Translator(JsonObject lines) =>
        new(new Dictionary<string, JsonObject>(StringComparer.Ordinal) { ["ar"] = lines, ["en"] = new JsonObject() });

    private sealed record FakeFile(long Length) : IUploadedFile;
}
