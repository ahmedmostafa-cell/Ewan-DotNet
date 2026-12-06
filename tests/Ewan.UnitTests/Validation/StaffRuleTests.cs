using Ewan.Application.Errors;
using Ewan.Application.Validation;

namespace Ewan.UnitTests.Validation;

/// <summary>S-030: the rules the dashboard staff FormRequests add — confirmed, same (strict), boolean (and the bool/int aliases).</summary>
[Trait("Category", "S030")]
public sealed class StaffRuleTests
{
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
    public async Task Confirmed_and_same_compare_strictly()
    {
        (await Errors(new() { ["new_password"] = "Secret12", ["new_password_confirmation"] = "Secret12" },
            ("new_password", "confirmed"), ("new_password_confirmation", "same:new_password"))).Should().BeEmpty();
        (await Errors(new() { ["new_password"] = "Secret12", ["new_password_confirmation"] = "Secret13" },
            ("new_password", "confirmed"), ("new_password_confirmation", "same:new_password")))
            .Should().Equal("new_password: The new password confirmation does not match.",
                "new_password_confirmation: The new password confirmation and new password must match.");
        (await Errors(new() { ["pin"] = 1234L, ["pin_confirmation"] = "1234" }, ("pin", "confirmed")))
            .Should().Equal(["pin: The pin confirmation does not match."], "=== : a number never equals its string");
        (await Errors(new() { ["pin"] = "1234" }, ("pin", "confirmed"))).Should().ContainSingle("a missing confirmation does not match");
    }

    [Fact]
    public async Task Boolean_accepts_only_php_booleans_and_their_integer_and_string_forms()
    {
        (await Errors(new() { ["a"] = true, ["b"] = false, ["c"] = 0L, ["d"] = 1L, ["e"] = "0", ["f"] = "1", ["g"] = 0, ["h"] = 1 },
            ("a", "boolean"), ("b", "boolean"), ("c", "boolean"), ("d", "boolean"), ("e", "bool"), ("f", "bool"), ("g", "boolean"), ("h", "boolean"))).Should().BeEmpty();
        (await Errors(new() { ["a"] = "true", ["b"] = 2L, ["c"] = "yes", ["d"] = 1.0 }, ("a", "bool"), ("b", "boolean"), ("c", "boolean"), ("d", "boolean")))
            .Should().Equal("a: The a field must be true or false.", "b: The b field must be true or false.", "c: The c field must be true or false.",
                "d: The d field must be true or false.");
        (await Errors(new() { ["n"] = "x" }, ("n", "int"))).Should().Equal("n: The n must be an integer.");
    }

    private sealed class Data(Dictionary<string, object?> values) : IValidationData
    {
        public bool Has(string path) => values.ContainsKey(path);

        public object? Value(string path) => values.GetValueOrDefault(path);

        public IReadOnlyList<string> Expand(string pattern) => [];
    }
}
