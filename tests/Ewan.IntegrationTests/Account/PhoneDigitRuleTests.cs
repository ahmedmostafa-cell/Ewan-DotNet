using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Ewan.Application.Identity;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Auth;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Account;

/// <summary>
/// Q-01 (QC F104, F200, F212): the routes Laravel held to 10–23 digits accept a 9-digit Saudi number. Phone change and
/// the provider's reset and store phone check the country's digit count, as sign-up does; the contact form takes the
/// API's 8–23 bound. Still-invalid inputs are refused.
/// </summary>
[Trait("Category", "Q01")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class PhoneDigitRuleTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string Password = "Secret12!";
    private static int _phone = 100;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A 9-digit Saudi mobile number nobody holds (the seed uses 510…).</summary>
    private static string NextPhone() => "512" + Interlocked.Increment(ref _phone).ToString("D6", CultureInfo.InvariantCulture);

    private async Task<Country> CountryAsync(string phoneCode)
    {
        await using var db = api.CreateContext();
        if (await db.Countries.FirstOrDefaultAsync(c => c.PhoneCode == phoneCode, Ct) is { } country)
        {
            return country;
        }

        // A country without phone_number_limit (the admin may leave it empty).
        country = new Country { PhoneCode = phoneCode, ShortName = "X" + phoneCode, ShowPhoneCode = "+" + phoneCode };
        db.Countries.Add(country);
        await db.SaveChangesAsync(Ct);
        return country;
    }

    private async Task<User> AccountAsync(string accountType, string phone, string phoneCode = "966", Action<User>? arrange = null, Action<Provider>? store = null)
    {
        var country = await CountryAsync(phoneCode);
        var user = new User
        {
            AccountType = accountType,
            FullName = "Q01 " + phone,
            Email = "q01-" + phone + "@ewan.test",
            PhoneCode = phoneCode,
            Phone = phone,
            Password = LaravelPasswordHasher.Hash(Password),
            IsActive = true,
            PhoneVerifiedAt = DateTime.UtcNow,
            CountryId = country.Id,
        };
        arrange?.Invoke(user);
        if (accountType == AccountTypes.Provider)
        {
            var provider = new Provider { StoreName = "Store " + phone, Email = "q01-s" + phone + "@ewan.test", PhoneCode = phoneCode, Phone = phone, RegisterCompleteStep = 2 };
            store?.Invoke(provider);
            user.Provider = provider;
        }

        await using var db = api.CreateContext();
        db.Users.Add(user);
        await db.SaveChangesAsync(Ct);
        return user;
    }

    private async Task<(User User, string Token)> SignedInAsync(string accountType, Action<Provider>? store = null)
    {
        var user = await AccountAsync(accountType, NextPhone(), store: store);
        var app = accountType == AccountTypes.Provider ? "provider" : "client";
        var (status, body) = await api.PostAsync($"/api/{app}/login", new JsonObject
        {
            ["phone"] = user.Phone,
            ["password"] = Password,
            ["country_id"] = user.CountryId,
            ["device_token"] = "q01-" + user.Phone,
            ["type"] = "android",
        });
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        return (user, body["data"]!["token"]!.GetValue<string>());
    }

    private static string[] Errors(JsonNode body, string key) => body["errors"]![key]!.AsArray().Select(e => e!.GetValue<string>()).ToArray();

    [Fact]
    public async Task Provider_password_reset_finishes_for_a_nine_digit_saudi_phone()
    {
        var saudi = await CountryAsync("966");
        var user = await AccountAsync(AccountTypes.Provider, NextPhone());

        (await api.PostAsync("/api/provider/forgot_password", new JsonObject { ["phone"] = "0" + user.Phone, ["country_id"] = saudi.Id })).Status.Should().Be(HttpStatusCode.OK);
        var (checkStatus, check) = await api.PostAsync("/api/provider/check_code", new JsonObject { ["phone"] = "0" + user.Phone, ["country_id"] = saudi.Id, ["code"] = "1111" });
        checkStatus.Should().Be(HttpStatusCode.OK, check.ToJsonString());
        (check["message"]!.GetValue<string>(), check["is_active"]!.GetValue<bool>()).Should().Be(("The entered code is correct", true), "Q-03 (F404): the key had no English line");

        var (resetStatus, reset) = await api.PostAsync("/api/provider/reset_password",
            new JsonObject { ["phone"] = user.Phone, ["country_id"] = saudi.Id, ["code"] = "1111", ["password"] = "Fresh-Pass9" });
        resetStatus.Should().Be(HttpStatusCode.OK, reset.ToJsonString());
        await using var db = api.CreateContext();
        LaravelPasswordHasher.Check("Fresh-Pass9", (await db.Users.FirstAsync(u => u.Id == user.Id, Ct)).Password).Should().BeTrue();
    }

    [Fact]
    public async Task Provider_check_code_refuses_a_phone_off_the_countrys_digit_count()
    {
        var saudi = await CountryAsync("966");
        var tenDigits = await AccountAsync(AccountTypes.Provider, NextPhone() + "1", arrange: u => u.ResetCode = "1111");

        var (status, body) = await api.PostAsync("/api/provider/check_code", new JsonObject { ["phone"] = tenDigits.Phone, ["country_id"] = saudi.Id, ["code"] = "1111" });

        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        Errors(body, "phone").Should().Equal("The phone must be 9 digits.");
    }

    [Fact]
    public async Task Provider_check_code_uses_the_8_to_23_bound_for_a_country_without_a_digit_count()
    {
        var bare = await CountryAsync("977");
        var eight = await AccountAsync(AccountTypes.Provider, "51234567", "977", u => u.ResetCode = "1111");
        var seven = await AccountAsync(AccountTypes.Provider, "5123456", "977", u => u.ResetCode = "1111");

        var (ok, accepted) = await api.PostAsync("/api/provider/check_code", new JsonObject { ["phone"] = eight.Phone, ["country_id"] = bare.Id, ["code"] = "1111" });
        var (refused, body) = await api.PostAsync("/api/provider/check_code", new JsonObject { ["phone"] = seven.Phone, ["country_id"] = bare.Id, ["code"] = "1111" });

        ok.Should().Be(HttpStatusCode.OK, accepted.ToJsonString());
        refused.Should().Be(HttpStatusCode.UnprocessableEntity);
        Errors(body, "phone").Should().Equal("The phone must be between 8 and 23 digits.");
    }

    [Theory]
    [InlineData("client")]
    [InlineData("provider")]
    public async Task Phone_change_accepts_a_nine_digit_saudi_phone(string accountType)
    {
        var (user, token) = await SignedInAsync(accountType);
        var phone = NextPhone();

        var (added, addBody) = await api.PostAsync($"/api/{accountType}/add_phone", new JsonObject { ["phone"] = "0" + phone, ["phone_code"] = "966" }, token);
        added.Should().Be(HttpStatusCode.OK, addBody.ToJsonString());
        var (verified, verifyBody) = await api.PostAsync($"/api/{accountType}/verify_phone", new JsonObject { ["phone"] = phone, ["phone_code"] = "966", ["code"] = "1111" }, token);
        verified.Should().Be(HttpStatusCode.OK, verifyBody.ToJsonString());

        await using var db = api.CreateContext();
        (await db.Users.Where(u => u.Id == user.Id).Select(u => u.Phone).FirstAsync(Ct)).Should().Be(phone);
    }

    [Fact]
    public async Task Phone_change_refuses_numbers_the_country_does_not_allow()
    {
        var (_, token) = await SignedInAsync(AccountTypes.Client);

        async Task<JsonNode> Refused(string route, string phone, string? phoneCode)
        {
            var (status, body) = await api.PostAsync(route, new JsonObject { ["phone"] = phone, ["phone_code"] = phoneCode, ["code"] = "1111" }, token);
            status.Should().Be(HttpStatusCode.UnprocessableEntity, phone);
            return body;
        }

        Errors(await Refused("/api/client/add_phone", NextPhone() + "1", "966"), "phone").Should().Equal("The phone must be exactly 9 digits for Saudi Arabia.");
        Errors(await Refused("/api/client/verify_phone", "51234567", "966"), "phone").Should().Equal("The phone must be exactly 9 digits for Saudi Arabia.");
        Errors(await Refused("/api/client/add_phone", "512a45678", "966"), "phone").Should().Contain("The phone must be a number.");
        // One leading 0 is dropped, leaving 9 digits.
        Errors(await Refused("/api/client/add_phone", "0123456789", "20"), "phone").Should().Equal("The phone must be exactly 10 digits and cannot start with 0 for Egypt.");

        // A code that names no country is refused by exists and never reaches the rule string; the phone takes the rule's default 8–15.
        var odd = await Refused("/api/client/add_phone", "512345678", "9|x");
        odd["errors"]!.AsObject().Select(e => e.Key).Should().Equal("phone_code");
        Errors(await Refused("/api/client/add_phone", "5123456", "9|x"), "phone").Should().Equal("The phone format is invalid for the selected country.");
        (await Refused("/api/client/add_phone", "512345678", null))["errors"]!.AsObject().Select(e => e.Key).Should().Equal("phone_code");
    }

    [Fact]
    public async Task Contact_accepts_a_nine_digit_saudi_phone_and_keeps_the_8_to_23_bound()
    {
        var (client, token) = await SignedInAsync(AccountTypes.Client);
        var phone = NextPhone();

        var (sent, sentBody) = await api.PostAsync("/api/client/contact", new JsonObject { ["full_name"] = "Q01 Client", ["phone"] = "0" + phone, ["content"] = "Saudi number" }, token);
        sent.Should().Be(HttpStatusCode.OK, sentBody.ToJsonString());
        (await api.PostAsync("/api/provider/contact", new JsonObject { ["phone"] = phone, ["content"] = "Saudi number" })).Status.Should().Be(HttpStatusCode.OK);
        await using (var db = api.CreateContext())
        {
            (await db.Contacts.CountAsync(c => c.Phone == phone, Ct)).Should().Be(2);
            (await db.Contacts.AnyAsync(c => c.Phone == phone && c.UserId == client.Id, Ct)).Should().BeTrue();
        }

        foreach (var (app, invalid) in new[] { ("client", "5123456"), ("client", new string('5', 24)), ("provider", "5123456") })
        {
            var (status, body) = await api.PostAsync($"/api/{app}/contact", new JsonObject { ["full_name"] = "Q01", ["phone"] = invalid, ["content"] = "Bad number" });
            status.Should().Be(HttpStatusCode.UnprocessableEntity, invalid);
            Errors(body, "phone").Should().Equal("The phone must be between 8 and 23 digits.");
        }
    }

    [Fact]
    public async Task Store_phone_takes_the_digit_count_of_the_phone_code_in_effect()
    {
        var (user, token) = await SignedInAsync(AccountTypes.Provider);
        var egypt = await CountryAsync("20");

        async Task<(HttpStatusCode Status, JsonNode Body)> Update(JsonObject fields) => await api.PostAsync("/api/provider/provider_data", fields, token);

        var phone = NextPhone();
        var (saved, savedBody) = await Update(new JsonObject { ["phone"] = "0" + phone });
        saved.Should().Be(HttpStatusCode.OK, savedBody.ToJsonString());

        var (tooLong, tooLongBody) = await Update(new JsonObject { ["phone"] = NextPhone() + "1" });
        tooLong.Should().Be(HttpStatusCode.UnprocessableEntity);
        Errors(tooLongBody, "phone").Should().Equal("The phone must be 9 digits.");

        var (egyptian, egyptianBody) = await Update(new JsonObject { ["country_id"] = egypt.Id, ["phone"] = "1012345678" });
        egyptian.Should().Be(HttpStatusCode.OK, egyptianBody.ToJsonString());

        await using var db = api.CreateContext();
        var store = await db.Providers.FirstAsync(p => p.UserId == user.Id, Ct);
        (store.Phone, store.PhoneCode).Should().Be(("1012345678", "20"));
    }

    [Fact]
    public async Task Store_phone_uses_the_8_to_23_bound_when_the_code_names_no_country()
    {
        var (_, token) = await SignedInAsync(AccountTypes.Provider, store: p => p.PhoneCode = "999");

        (await api.PostAsync("/api/provider/provider_data", new JsonObject { ["phone"] = "5123456789" }, token)).Status.Should().Be(HttpStatusCode.OK);
        var (status, body) = await api.PostAsync("/api/provider/provider_data", new JsonObject { ["phone"] = "5123456" }, token);

        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        Errors(body, "phone").Should().Equal("The phone must be between 8 and 23 digits.");
    }
}
