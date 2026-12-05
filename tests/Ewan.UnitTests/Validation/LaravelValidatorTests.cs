using System.Collections;
using Ewan.Application.Errors;
using Ewan.Application.Storage;
using Ewan.Application.Validation;

namespace Ewan.UnitTests.Validation;

/// <summary>S-016 FR-005: Laravel 8 <c>Validator::passes</c> semantics and messages for the rules Ewan uses.</summary>
[Trait("Category", "S016")]
public sealed class LaravelValidatorTests
{
    private static readonly UploadedFileContent Image = new("flag.png", "image/png", new byte[2048]);
    private static readonly UploadedFileContent Broken = new("flag.png", "image/png", [], error: 4);

    private static async Task<string[]> Errors(Dictionary<string, object?> data, params (string Attribute, string Rules)[] rules)
    {
        try
        {
            await LaravelValidator.ValidateAsync(new Data(data), rules.Select(r => KeyValuePair.Create(r.Attribute, r.Rules)).ToList(), "en", CancellationToken.None,
                (attribute, value, parameters, _) => Task.FromResult(!Equals(value, "966") || parameters.Contains("1")));
            return [];
        }
        catch (LaravelValidationException failure)
        {
            return failure.Errors.SelectMany(e => e.Value.Select(m => $"{e.Key}: {m}")).ToArray();
        }
    }

    [Fact]
    public async Task Required_fails_on_absent_null_blank_and_empty_values_and_stops_the_attribute()
    {
        (await Errors([], ("name", "required|string|between:2,45"))).Should().Equal(["name: The حقل الاسم field is required."], "Ewan's en attribute names are Arabic (Laravel parity)");
        (await Errors(new() { ["name"] = " \t" }, ("name", "required|string"))).Should().Equal("name: The حقل الاسم field is required.");
        (await Errors(new() { ["area"] = new List<object?>() }, ("area", "required|array"))).Should().ContainSingle();
        (await Errors(new() { ["image"] = Broken }, ("image", "required|file"))).Should().ContainSingle();
        (await Errors(new() { ["image"] = Image, ["n"] = 0L, ["b"] = false }, ("image", "required|file"), ("n", "required"), ("b", "required"))).Should().BeEmpty();
    }

    [Fact]
    public async Task Non_implicit_rules_skip_absent_blank_and_nullable_null_values()
    {
        (await Errors([], ("short_name", "string"))).Should().BeEmpty("absent");
        (await Errors(new() { ["short_name"] = "  " }, ("short_name", "string|between:2,4"))).Should().BeEmpty("blank strings are not validatable");
        (await Errors(new() { ["slug"] = null }, ("slug", "nullable|string|between:2,45"))).Should().BeEmpty();
        (await Errors(new() { ["slug"] = null }, ("slug", "string"))).Should().Equal("slug: The slug must be a string.");
    }

    [Fact]
    public async Task Type_rules_follow_php()
    {
        (await Errors(new() { ["a"] = 5L, ["b"] = " 1.5e3 ", ["c"] = ".5", ["d"] = 2.5 }, ("a", "numeric"), ("b", "numeric"), ("c", "numeric"), ("d", "numeric"))).Should().BeEmpty();
        (await Errors(new() { ["a"] = "12a", ["b"] = true, ["c"] = "0x1A" }, ("a", "numeric"), ("b", "numeric"), ("c", "numeric")))
            .Should().Equal("a: The a must be a number.", "b: The b must be a number.", "c: The c must be a number.");
        (await Errors(new() { ["a"] = 12L, ["f"] = "x" }, ("a", "string"), ("f", "file"))).Should().Equal("a: The a must be a string.", "f: The f must be a file.");
        (await Errors(new() { ["a"] = "x" }, ("a", "array"))).Should().Equal("a: The a must be an array.");
    }

    [Fact]
    public async Task Digits_between_in_and_sizes()
    {
        (await Errors(new() { ["p"] = "966", ["q"] = 20L }, ("p", "digits_between:1,3"), ("q", "digits_between:1,3"))).Should().BeEmpty();
        (await Errors(new() { ["p"] = "9661", ["q"] = "+20", ["r"] = true }, ("p", "digits_between:1,3"), ("q", "digits_between:1,3"), ("r", "digits_between:2,3")))
            .Should().Equal("p: The p must be between 1 and 3 digits.", "q: The q must be between 1 and 3 digits.", "r: The r must be between 2 and 3 digits.");
        (await Errors(new() { ["c"] = "asia", ["d"] = "mars", ["e"] = new List<object?> { "asia" } }, ("c", "in:africa,asia"), ("d", "in:africa,asia"), ("e", "in:asia")))
            .Should().Equal("d: The selected d is invalid.", "e: The selected e is invalid.");
        (await Errors(new() { ["n"] = "مصر", ["m"] = "م" }, ("n", "string|between:2,45"), ("m", "string|between:2,45")))
            .Should().Equal("m: The m must be between 2 and 45 characters.");
        (await Errors(new() { ["area"] = new List<object?> { 1L, 2L, 3L } }, ("area", "array|min:4"))).Should().Equal("area: The الاحداثيات must have at least 4 items.");
        (await Errors(new() { ["l"] = "5" }, ("l", "numeric|min:9"))).Should().Equal("l: The l must be at least 9.");
        (await Errors(new() { ["f"] = Image }, ("f", "file|between:1,1"))).Should().Equal("f: The f must be between 1 and 1 kilobytes.");
        (await Errors(new() { ["f"] = Image }, ("f", "file|min:2"))).Should().BeEmpty();
    }

    [Fact]
    public async Task Php_string_conversion_and_size_types()
    {
        (await Errors(new() { ["r"] = 2.5, ["z"] = 3L }, ("r", "in:2.5"), ("z", "in:3"))).Should().BeEmpty("floats and ints compare as PHP strings");
        (await Errors(new() { ["f"] = false }, ("f", "digits_between:1,3"))).Should().ContainSingle("false is the empty string");
        (await Errors(new() { ["n"] = null }, ("n", "in:a"))).Should().ContainSingle("a present null (no nullable rule) is validated as the empty string");
        (await Errors(new() { ["file"] = Image }, ("file", "in:flag.png"))).Should().ContainSingle("an upload never equals a listed value");
        (await Errors(new() { ["l"] = "abc" }, ("l", "numeric|min:9"))).Should().HaveCount(2, "a non-number is measured by length");
        (await Errors(new() { ["s"] = "12345" }, ("s", "string|between:2,4"))).Should().ContainSingle("a numeric string without a numeric rule is measured by length");
    }

    [Fact]
    public async Task Integer_url_email_and_max()
    {
        (await Errors(new() { ["a"] = 5L, ["b"] = " 12 ", ["c"] = "-3" }, ("a", "integer"), ("b", "integer"), ("c", "integer"))).Should().BeEmpty();
        (await Errors(new() { ["a"] = "1.5", ["b"] = "012", ["c"] = 2.0 }, ("a", "integer"), ("b", "integer"), ("c", "integer"))).Should().HaveCount(3);
        (await Errors(new() { ["u"] = "https://ewan.test/x", ["v"] = "ftp://files.test" }, ("u", "url"), ("v", "url"))).Should().BeEmpty();
        (await Errors(new() { ["u"] = "www.ewan.test", ["v"] = "mailto:a@b.c", ["w"] = 5L }, ("u", "url"), ("v", "url"), ("w", "url"))).Should().HaveCount(3);
        (await Errors(new() { ["e"] = "a@b.test" }, ("e", "email"))).Should().BeEmpty();
        (await Errors(new() { ["e"] = "not mail", ["f"] = "Name <a@b.test>", ["g"] = 1L }, ("e", "email"), ("f", "email"), ("g", "email"))).Should().HaveCount(3);
        (await Errors(new() { ["s"] = "abcd", ["n"] = "5", ["i"] = "7" }, ("s", "string|max:3"), ("n", "numeric|max:0"), ("i", "integer|max:7"))).Should().Equal(
            "s: The s must not be greater than 3 characters.", "n: The n must not be greater than 0.");
    }

    [Fact]
    public async Task Wildcards_expand_over_the_data_and_errors_keep_rule_order()
    {
        var area = new List<object?> { new Dictionary<string, object?> { ["lat"] = "x", ["lng"] = 1L }, new Dictionary<string, object?> { ["lat"] = 2L, ["lng"] = "y" } };

        (await Errors(new() { ["area"] = area }, ("area.*.lat", "nullable|numeric"), ("area.*.lng", "nullable|numeric")))
            .Should().Equal("area.0.lat: The area.0.lat must be a number.", "area.1.lng: The area.1.lng must be a number.");
        (await Errors([], ("area.*.lat", "required"))).Should().BeEmpty("a wildcard with no matching data applies to nothing");
        (await Errors(new() { ["area"] = area }, ("area.*.lat", "numeric"), ("zone", "required")))
            .Should().Equal("zone: The zone field is required.", "area.0.lat: The area.0.lat must be a number.");
    }

    [Fact]
    public async Task Unique_runs_last_only_while_the_attribute_is_clean()
    {
        (await Errors(new() { ["phone_code"] = "966" }, ("phone_code", "required|numeric|unique:countries"))).Should().Equal("phone_code: The كود الدولة  has already been taken.");
        (await Errors(new() { ["phone_code"] = "966" }, ("phone_code", "required|numeric|unique:countries,1"))).Should().BeEmpty("the ignored row");
        (await Errors(new() { ["phone_code"] = "9661x" }, ("phone_code", "numeric|unique:countries"))).Should().ContainSingle().Which.Should().EndWith("must be a number.");
        await FluentActions.Awaiting(() => LaravelValidator.ValidateAsync(new Data(new() { ["p"] = "1" }), [KeyValuePair.Create("p", "unique:countries")], "en", CancellationToken.None))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("*unique on*database check*");
    }

    [Fact]
    public async Task Exists_uses_its_own_check_and_runs_only_while_clean()
    {
        static Task<string[]> Run(Dictionary<string, object?> data, string rules)
        {
            return Collect(() => LaravelValidator.ValidateAsync(new Data(data), [KeyValuePair.Create("country_id", rules)], "en", CancellationToken.None,
                unique: (_, _, _, _) => throw new InvalidOperationException("unique must not run"),
                exists: (_, value, parameters, _) => Task.FromResult(parameters.SequenceEqual(["countries", "id"]) && Equals(value, "1"))));
        }

        (await Run(new() { ["country_id"] = "1" }, "required|exists:countries,id")).Should().BeEmpty();
        (await Run(new() { ["country_id"] = "9" }, "required|exists:countries,id")).Should().Equal("country_id: The selected حقل الدولة is invalid.");
        (await Run(new() { ["country_id"] = "x" }, "numeric|exists:countries,id")).Should().ContainSingle().Which.Should().EndWith("must be a number.");
        await FluentActions.Awaiting(() => LaravelValidator.ValidateAsync(new Data(new() { ["c"] = "1" }), [KeyValuePair.Create("c", "exists:countries,id")], "en", CancellationToken.None))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("*exists on*");
    }

    private static async Task<string[]> Collect(Func<Task> validate)
    {
        try
        {
            await validate();
            return [];
        }
        catch (LaravelValidationException failure)
        {
            return failure.Errors.SelectMany(e => e.Value.Select(m => $"{e.Key}: {m}")).ToArray();
        }
    }

    [Fact]
    public async Task Unknown_rules_and_bad_arguments_are_refused()
    {
        await FluentActions.Awaiting(() => Errors([], ("a", "regex:/x/"))).Should().ThrowAsync<InvalidOperationException>().WithMessage("*regex*");
        await FluentActions.Awaiting(() => LaravelValidator.ValidateAsync(null!, [], "en", CancellationToken.None)).Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => LaravelValidator.ValidateAsync(new Data([]), null!, "en", CancellationToken.None)).Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public async Task Messages_follow_the_request_locale()
    {
        var failure = await FluentActions.Awaiting(() => LaravelValidator.ValidateAsync(new Data([]), [KeyValuePair.Create("name", "required")], "ar", CancellationToken.None))
            .Should().ThrowAsync<LaravelValidationException>();

        failure.Which.Errors.Single().Value.Single().Should().NotContain("field is required");
    }

    /// <summary>Request data as nested dictionaries/lists, read by dotted path like <c>Arr::get</c>.</summary>
    private sealed class Data(Dictionary<string, object?> root) : IValidationData
    {
        public bool Has(string path) => Resolve(path, out _);

        public object? Value(string path) => Resolve(path, out var value) ? value : null;

        public IReadOnlyList<string> Expand(string pattern)
        {
            var results = new List<string> { "" };
            foreach (var segment in pattern.Split('.'))
            {
                results = segment == "*"
                    ? results.SelectMany(prefix => Value(prefix) is IList list ? Enumerable.Range(0, list.Count).Select(i => Join(prefix, i.ToString(System.Globalization.CultureInfo.InvariantCulture))) : []).ToList()
                    : results.Select(prefix => Join(prefix, segment)).ToList();
            }

            return results.Where(Has).ToList();
        }

        private static string Join(string prefix, string segment) => prefix.Length == 0 ? segment : prefix + "." + segment;

        private bool Resolve(string path, out object? value)
        {
            object? node = root;
            foreach (var segment in path.Split('.'))
            {
                switch (node)
                {
                    case Dictionary<string, object?> map when map.TryGetValue(segment, out var child):
                        node = child;
                        break;
                    case IList list when int.TryParse(segment, out var index) && index < list.Count:
                        node = list[index];
                        break;
                    default:
                        value = null;
                        return false;
                }
            }

            value = node;
            return true;
        }
    }
}
