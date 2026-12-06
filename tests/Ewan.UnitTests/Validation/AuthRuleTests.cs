using Ewan.Application.Errors;
using Ewan.Application.Validation;

namespace Ewan.UnitTests.Validation;

/// <summary>S-026: the rules the client auth FormRequests add — regex (commas kept), required_with, PhoneNumberByCountry.</summary>
[Trait("Category", "S026")]
public sealed class AuthRuleTests
{
    private const string StrongPassword = "regex:/^(?=.*?[A-Z])(?=.*?[a-z])(?=.*?[0-9])(?=.*?[#?!@$%^&*-]).{8,}$/";

    private static async Task<string[]> Errors(Dictionary<string, object?> data, params (string Attribute, string Rules)[] rules)
    {
        try
        {
            await LaravelValidator.ValidateAsync(new Data(data), rules.Select(r => KeyValuePair.Create(r.Attribute, r.Rules)).ToList(), "en", CancellationToken.None);
            return [];
        }
        catch (LaravelValidationException failure)
        {
            return failure.Errors.SelectMany(e => e.Value.Select(m => $"{e.Key}: {m}")).ToArray();
        }
    }

    [Fact]
    public async Task Regex_keeps_commas_and_matches_strings_and_numbers_only()
    {
        (await Errors(new() { ["password"] = "Abcdef1!" }, ("password", "required|min:6|" + StrongPassword))).Should().BeEmpty();
        (await Errors(new() { ["password"] = "abcdefg1" }, ("password", "required|min:6|" + StrongPassword)))
            .Should().Equal("password: The حقل كلمة المرور format is invalid.");
        (await Errors(new() { ["e"] = "a@b.co", ["f"] = "a@b", ["n"] = 12L, ["l"] = new List<object?> { "a@b.co" } },
                ("e", "regex:/^\\S+@\\S+\\.\\S+$/"), ("f", "regex:/^\\S+@\\S+\\.\\S+$/"), ("n", "regex:/^\\d+$/"), ("l", "regex:/./")))
            .Should().Equal("f: The f format is invalid.", "l: The l format is invalid.");
        (await Errors(new() { ["c"] = "ABC" }, ("c", "regex:/^abc$/i"))).Should().BeEmpty();
        LaravelValidator.PhpRegex("#a.b#ms").Options.Should().HaveFlag(System.Text.RegularExpressions.RegexOptions.Multiline)
            .And.HaveFlag(System.Text.RegularExpressions.RegexOptions.Singleline);
        LaravelValidator.PhpRegex("/a b/xu").Options.Should().HaveFlag(System.Text.RegularExpressions.RegexOptions.IgnorePatternWhitespace);
        foreach (var flag in "AejnotvwzX")
        {
            FluentActions.Invoking(() => LaravelValidator.PhpRegex("/a/" + flag)).Should().Throw<InvalidOperationException>().WithMessage($"*'{flag}'*");
        }
    }

    [Fact]
    public async Task Required_with_is_implicit_only_when_another_field_is_present()
    {
        (await Errors([], ("country_id", "required_with:city_id"))).Should().BeEmpty();
        (await Errors(new() { ["city_id"] = "  " }, ("country_id", "required_with:city_id"))).Should().BeEmpty("a blank other field is not present");
        (await Errors(new() { ["city_id"] = 3L }, ("country_id", "required_with:city_id|exists:countries,id")))
            .Should().Equal("country_id: The حقل الدولة field is required when حقل المدينة is present.");
        (await Errors(new() { ["city_id"] = 3L, ["country_id"] = 1L }, ("country_id", "required_with:city_id"))).Should().BeEmpty();
    }

    [Fact]
    public async Task Phone_number_by_country_counts_digits_per_code()
    {
        (await Errors(new() { ["a"] = "512345678", ["b"] = "1012345678", ["c"] = "12345678", ["d"] = 512345678L },
            ("a", "phone_number_by_country:966"), ("b", "phone_number_by_country:20"), ("c", "phone_number_by_country:"), ("d", "phone_number_by_country:966"))).Should().BeEmpty();
        (await Errors(new() { ["phone"] = "5123456789" }, ("phone", "required|numeric|phone_number_by_country:966")))
            .Should().Equal("phone: The phone must be exactly 9 digits for Saudi Arabia.");
        (await Errors(new() { ["phone"] = "0123456789", ["p2"] = "101234567" }, ("phone", "phone_number_by_country:20"), ("p2", "phone_number_by_country:20")))
            .Should().Equal("phone: The phone must be exactly 10 digits and cannot start with 0 for Egypt.", "p2: The p2 must be exactly 10 digits and cannot start with 0 for Egypt.");
        (await Errors(new() { ["phone"] = "1234567", ["p2"] = "1234567890123456" }, ("phone", "phone_number_by_country:44"), ("p2", "phone_number_by_country:")))
            .Should().Equal("phone: The phone format is invalid for the selected country.", "p2: The p2 format is invalid for the selected country.");
        (await Errors(new() { ["phone"] = "51234567a" }, ("phone", "numeric|phone_number_by_country:966")))
            .Should().Equal("phone: The phone must be a number.", "phone: The phone must be exactly 9 digits for Saudi Arabia.");
    }

    [Fact]
    [Trait("Category", "S027")]
    public async Task Custom_closure_rules_fail_with_their_own_message_after_the_string_rules()
    {
        Task<string?> OldPassword(string attribute, object? value, CancellationToken ct) =>
            Task.FromResult(Equals(value, "Secret1!") ? null : "The old :attribute is incorrect");
        async Task<string[]> Run(object? value)
        {
            try
            {
                await LaravelValidator.ValidateAsync(new Data(new() { ["pass_word"] = value }), [KeyValuePair.Create("pass_word", "required|min:6|custom")], "en",
                    CancellationToken.None, custom: OldPassword);
                return [];
            }
            catch (LaravelValidationException failure)
            {
                return failure.Errors.SelectMany(e => e.Value).ToArray();
            }
        }

        (await Run("Secret1!")).Should().BeEmpty();
        (await Run("abc")).Should().Equal("The pass word must be at least 6 characters.", "The old pass word is incorrect");
        (await Run(null)).Should().Equal("The pass word field is required.");
        await FluentActions.Awaiting(() => Errors(new() { ["a"] = "x" }, ("a", "custom"))).Should().ThrowAsync<InvalidOperationException>().WithMessage("*closure*");
    }

    [Fact]
    [Trait("Category", "S028")]
    public async Task Digits_needs_exactly_that_many_digits()
    {
        (await Errors(new() { ["phone"] = "512345678" }, ("phone", "digits:9"))).Should().BeEmpty();
        (await Errors(new() { ["phone"] = 512345678L }, ("phone", "digits:9"))).Should().BeEmpty();
        (await Errors(new() { ["phone"] = "51234567" }, ("phone", "digits:9"))).Should().Equal("phone: The phone must be 9 digits.");
        (await Errors(new() { ["phone"] = "51234567a" }, ("phone", "digits:9"))).Should().Equal("phone: The phone must be 9 digits.");
        (await Errors(new() { ["phone"] = "512345678" }, ("phone", "digits:"))).Should().Equal(["phone: The phone must be  digits."], "a country without a limit admits no length");
    }

    [Fact]
    [Trait("Category", "S028")]
    public async Task Form_request_messages_replace_the_default_for_their_attribute_and_rule()
    {
        async Task<string[]> Run(object? value)
        {
            try
            {
                await LaravelValidator.ValidateAsync(new Data(new() { ["phone"] = value, ["email"] = value }),
                    [KeyValuePair.Create("phone", "required|email"), KeyValuePair.Create("email", "required|email")], "en", CancellationToken.None,
                    messages: new Dictionary<string, string> { ["phone.email"] = "Enter a valid :attribute", ["phone.digits_between"] = "unused" });
                return [];
            }
            catch (LaravelValidationException failure)
            {
                return failure.Errors.SelectMany(e => e.Value).ToArray();
            }
        }

        (await Run("nope")).Should().Equal("Enter a valid phone", "The email must be a valid email address.");
        (await Run(null)).Should().Equal("The phone field is required.", "The email field is required.");
    }

    private sealed class Data(Dictionary<string, object?> values) : IValidationData
    {
        public bool Has(string path) => values.ContainsKey(path);

        public object? Value(string path) => values.GetValueOrDefault(path);

        public IReadOnlyList<string> Expand(string pattern) => [];
    }
}
