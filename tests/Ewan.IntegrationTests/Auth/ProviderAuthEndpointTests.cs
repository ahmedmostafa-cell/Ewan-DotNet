using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Ewan.Application.Identity;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Auth;

/// <summary>
/// S-028 behaviour the seed-agnostic goldens cannot reach: the login branches (unverified with SMS, incomplete, inactive,
/// banned, staff), the derived register step, step 2 re-runs and categories, the arrears flag, Egyptian (10-digit)
/// check-code paths and the 404s raised before validation.
/// </summary>
[Trait("Category", "S028")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class ProviderAuthEndpointTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string Password = "Secret12!";
    private static int _phone = 100;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string NextPhone(string prefix = "514") => prefix + Interlocked.Increment(ref _phone).ToString("D6", CultureInfo.InvariantCulture);

    private async Task<Country> CountryAsync(string phoneCode)
    {
        await using var db = api.CreateContext();
        return await db.Countries.FirstAsync(c => c.PhoneCode == phoneCode, Ct);
    }

    /// <summary>A country no account uses and without a phone limit (created once per code).</summary>
    private async Task<long> BareCountryAsync(string phoneCode)
    {
        await using var db = api.CreateContext();
        if (await db.Countries.Where(c => c.PhoneCode == phoneCode).Select(c => (long?)c.Id).FirstOrDefaultAsync(Ct) is { } id)
        {
            return id;
        }

        var country = new Country { PhoneCode = phoneCode, ShortName = "X" + phoneCode, ShowPhoneCode = "+" + phoneCode };
        db.Countries.Add(country);
        await db.SaveChangesAsync(Ct);
        return country.Id;
    }

    private async Task<User> AccountAsync(string phone, Action<User>? arrange = null, Action<Provider>? store = null, string phoneCode = "966")
    {
        var country = await CountryAsync(phoneCode);
        await using var db = api.CreateContext();
        var user = new User
        {
            AccountType = AccountTypes.Provider,
            FullName = "Provider " + phone,
            Email = phone + "@ewan.test",
            PhoneCode = phoneCode,
            Phone = phone,
            Password = LaravelPasswordHasher.Hash(Password),
            IsActive = true,
            PhoneVerifiedAt = DateTime.UtcNow,
            CountryId = country.Id,
            Locale = "ar",
        };
        arrange?.Invoke(user);
        if (store is not null)
        {
            var provider = new Provider { StoreName = "Store " + phone, Email = "store" + phone + "@ewan.test", PhoneCode = phoneCode, Phone = phone, RegisterCompleteStep = 2 };
            store(provider);
            user.Provider = provider;
        }

        db.Users.Add(user);
        await db.SaveChangesAsync(Ct);
        return user;
    }

    private static JsonObject LoginBody(User user, string? password = null, string device = "provider-device") => new()
    {
        ["phone"] = user.Phone,
        ["password"] = password ?? Password,
        ["country_id"] = user.CountryId,
        ["device_token"] = device,
        ["type"] = "android",
    };

    private async Task<(long Parent, long Child, long OtherChild, long Root)> CategoriesAsync()
    {
        await using var db = api.CreateContext();
        var children = await db.Categories.Where(c => c.ParentId != null).OrderBy(c => c.Id).Take(3).ToListAsync(Ct);
        var other = children.First(c => c.ParentId != children[0].ParentId);
        var root = await db.Categories.Where(c => c.ParentId == null && c.Id != children[0].ParentId && c.Id != other.ParentId).Select(c => c.Id).FirstAsync(Ct);
        return (children[0].ParentId!.Value, children[0].Id, other.Id, root);
    }

    private async Task<JsonObject> StoreBody(string phone, params long[] categories)
    {
        var saudi = await CountryAsync("966");
        await using var db = api.CreateContext();
        var city = await db.Cities.FirstAsync(c => c.CountryId == saudi.Id, Ct);
        var district = await db.Districts.FirstAsync(d => d.CityId == city.Id, Ct);
        return new JsonObject
        {
            ["store_name"] = "Store " + phone,
            ["email"] = "shop" + phone + "@ewan.test",
            ["country_id"] = saudi.Id,
            ["phone"] = phone,
            ["category_ids"] = new JsonArray(categories.Select(c => (JsonNode?)c).ToArray()),
            ["city_id"] = city.Id,
            ["district_id"] = district.Id,
        };
    }

    private async Task<string> IncompleteTokenAsync(User user)
    {
        var (status, body) = await api.PostAsync("/api/provider/login", LoginBody(user));
        status.Should().Be(HttpStatusCode.Forbidden);
        return body["token"]!.GetValue<string>();
    }

    [Fact]
    public async Task Register_creates_an_unverified_provider_without_a_store_or_wallet()
    {
        var phone = NextPhone();
        var saudi = await CountryAsync("966");
        var (status, body) = await api.PostFormAsync("/api/provider/first_step_for_register",
            [("full_name", "Avatar Store"), ("email", phone + "@ewan.test"), ("password", Password), ("country_id", saudi.Id.ToString(CultureInfo.InvariantCulture)), ("phone", "0" + phone)],
            "avatar");

        status.Should().Be(HttpStatusCode.OK);
        body["dev_message"]!.GetValue<long>().Should().Be(1111);
        await using var db = api.CreateContext();
        var user = await db.Users.Include(u => u.Provider).FirstAsync(u => u.Phone == phone, Ct);
        (user.AccountType, user.CountryId, user.IsActive, user.VerifiedCode, user.Provider).Should().Be((AccountTypes.Provider, saudi.Id, false, "1111", (Provider?)null));
        File.Exists(Path.Combine(api.StorageRoot, "public", "images", "user", user.AvatarFile!)).Should().BeTrue();
        (await db.Wallets.AnyAsync(w => w.UserId == user.Id, Ct)).Should().BeFalse("step 1 creates no wallet");

        var (again, errors) = await api.PostAsync("/api/provider/first_step_for_register", new JsonObject
        {
            ["full_name"] = "Again",
            ["email"] = phone + "@ewan.test",
            ["password"] = Password,
            ["country_id"] = saudi.Id,
            ["phone"] = phone,
        });
        again.Should().Be(HttpStatusCode.UnprocessableEntity);
        errors["errors"]!.AsObject().Select(e => e.Key).Should().Equal("email", "phone");
    }

    [Fact]
    public async Task Register_answers_404_without_a_country_and_admits_no_phone_when_the_country_has_no_limit()
    {
        (await api.PostAsync("/api/provider/first_step_for_register", new JsonObject { ["country_id"] = 999999 })).Status.Should().Be(HttpStatusCode.NotFound);

        var id = await BareCountryAsync("881");
        var (status, body) = await api.PostAsync("/api/provider/first_step_for_register", new JsonObject
        {
            ["full_name"] = "No Limit",
            ["email"] = "nolimit@ewan.test",
            ["password"] = Password,
            ["country_id"] = id,
            ["phone"] = "123456789",
        });
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        body["errors"]!["phone"]![0]!.GetValue<string>().Should().Be("The phone must be  digits.");
    }

    [Fact]
    public async Task Register_with_sms_on_returns_a_random_code_and_texts_nobody()
    {
        await api.SettingAsync("use_sms_service", "enable");
        try
        {
            var phone = NextPhone();
            var (status, body) = await api.PostAsync("/api/provider/first_step_for_register", new JsonObject
            {
                ["full_name"] = "Sms Store",
                ["email"] = phone + "@ewan.test",
                ["password"] = Password,
                ["country_id"] = (await CountryAsync("966")).Id,
                ["phone"] = phone,
            });
            status.Should().Be(HttpStatusCode.OK);
            body["dev_message"]!.GetValue<long>().Should().BeInRange(1111, 9999);
            api.Sms.Sent.Should().NotContain(s => s.Mobile == phone);

            var unverified = await AccountAsync(NextPhone(), u => (u.IsActive, u.PhoneVerifiedAt) = (false, null));
            var (login, answer) = await api.PostAsync("/api/provider/login", LoginBody(unverified));
            login.Should().Be(HttpStatusCode.Forbidden);
            var code = answer["dev_message"]!.GetValue<long>();
            api.Sms.Sent.Should().Contain(s => s.Mobile == unverified.Phone && s.Message.Contains(code.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal));
        }
        finally
        {
            await api.SettingAsync("use_sms_service", null);
        }
    }

    [Fact]
    [Trait("Category", "Q05")]
    public async Task Edit_number_rejects_unknown_input_moves_unverified_accounts_and_404s_verified_ones()
    {
        var saudi = await CountryAsync("966");
        var (status, body) = await api.PostAsync("/api/provider/edit_number", new JsonObject { ["old_country_id"] = "abc", ["country_id"] = saudi.Id, ["old_phone"] = "599999998", ["phone"] = "1" });
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("old_country_id", "old_phone");

        var pending = await AccountAsync(NextPhone(), u => (u.IsActive, u.PhoneVerifiedAt, u.VerifiedCode) = (false, null, "1234"));
        var moved = NextPhone();
        var (ok, answer) = await api.PostAsync("/api/provider/edit_number", new JsonObject { ["old_country_id"] = saudi.Id, ["country_id"] = saudi.Id, ["old_phone"] = pending.Phone, ["phone"] = moved });
        ok.Should().Be(HttpStatusCode.OK);
        answer["dev_message"]!.GetValue<string>().Should().Be("1111", "Q-05 (E5): the new number gets a new code, stored (development code 1111); Laravel kept the old one");
        await using (var db = api.CreateContext())
        {
            (await db.Users.Where(u => u.Id == pending.Id).Select(u => u.VerifiedCode).SingleAsync(Ct)).Should().Be("1111");
        }

        var verified = await AccountAsync(NextPhone());
        (await api.PostAsync("/api/provider/edit_number", new JsonObject { ["old_country_id"] = saudi.Id, ["country_id"] = saudi.Id, ["old_phone"] = verified.Phone, ["phone"] = NextPhone() }))
            .Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Verify_activates_only_the_matching_unverified_provider()
    {
        var saudi = await CountryAsync("966");
        (await api.PostAsync("/api/provider/verify", new JsonObject { ["phone"] = "599999997", ["country_id"] = saudi.Id, ["code"] = "1111" })).Status.Should().Be(HttpStatusCode.NotFound);

        await AccountAsync(NextPhone(), u => (u.IsActive, u.PhoneVerifiedAt, u.VerifiedCode) = (false, null, "7001"));
        var other = await AccountAsync(NextPhone(), u => (u.IsActive, u.PhoneVerifiedAt, u.VerifiedCode) = (false, null, "7002"));
        (await api.PostAsync("/api/provider/verify", new JsonObject { ["phone"] = other.Phone, ["country_id"] = saudi.Id, ["code"] = "7001" }))
            .Status.Should().Be(HttpStatusCode.NotFound, "the code exists, but not on this account");

        var verified = await AccountAsync(NextPhone(), u => u.ResetCode = "7003");
        (await api.PostAsync("/api/provider/verify", new JsonObject { ["phone"] = verified.Phone, ["country_id"] = saudi.Id, ["code"] = "7003" }))
            .Status.Should().Be(HttpStatusCode.NotFound, "a verified account checks reset codes, then finds no unverified row");

        var (status, body) = await api.PostAsync("/api/provider/verify", new JsonObject { ["phone"] = other.Phone, ["country_id"] = saudi.Id, ["code"] = 7002, ["device_token"] = "verify-device", ["type"] = "ios" });
        status.Should().Be(HttpStatusCode.OK);
        body["data"]!["is_pay_his_arrears"]!.GetValue<bool>().Should().BeFalse();
        body["data"]!["token"]!.GetValue<string>().Should().NotBeEmpty();
        await using var db = api.CreateContext();
        var user = await db.Users.FirstAsync(u => u.Id == other.Id, Ct);
        (user.IsActive, user.VerifiedCode, user.PhoneVerifiedAt is not null).Should().Be((true, (string?)null, true));
        (await db.Devices.AnyAsync(d => d.UserId == other.Id && d.DeviceToken == "verify-device", Ct)).Should().BeTrue();
    }

    [Fact]
    public async Task Resend_and_forgot_respect_the_phone_code_the_type_and_the_email_verification_setting()
    {
        var saudi = await CountryAsync("966");
        var egypt = await CountryAsync("20");
        await AccountAsync(NextPhone("1012"), phoneCode: "20");
        var saudiUser = await AccountAsync(NextPhone(), u => u.VerifiedCode = "4444");
        (await api.PostAsync("/api/provider/resend_code", new JsonObject { ["phone"] = saudiUser.Phone, ["country_id"] = egypt.Id })).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.PostAsync("/api/provider/forgot_password", new JsonObject { ["phone"] = saudiUser.Phone, ["country_id"] = egypt.Id })).Status.Should().Be(HttpStatusCode.NotFound);

        await api.SettingAsync("verification_type", "email");
        try
        {
            var (status, body) = await api.PostAsync("/api/provider/resend_code", new JsonObject { ["phone"] = saudiUser.Phone, ["country_id"] = saudi.Id });
            status.Should().Be(HttpStatusCode.OK);
            body["dev_message"]!.GetValue<string>().Should().Be("4444");
        }
        finally
        {
            await api.SettingAsync("verification_type", null);
        }

        (await api.PostAsync("/api/provider/resend_code", new JsonObject { ["phone"] = saudiUser.Phone, ["country_id"] = saudi.Id })).Body["dev_message"]!.GetValue<string>().Should().Be("1111");
        var (forgot, code) = await api.PostAsync("/api/provider/forgot_password", new JsonObject { ["phone"] = saudiUser.Phone, ["country_id"] = saudi.Id });
        forgot.Should().Be(HttpStatusCode.OK);
        code["data"]!["code"]!.GetValue<string>().Should().Be("1111");

        var client = await AccountAsync(NextPhone(), u => u.AccountType = AccountTypes.Client);
        (await api.PostAsync("/api/provider/forgot_password", new JsonObject { ["phone"] = client.Phone, ["country_id"] = saudi.Id })).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Check_code_reaches_its_three_answers_with_ten_digit_phones()
    {
        var egypt = await CountryAsync("20");
        (await api.PostAsync("/api/provider/check_code", new JsonObject { ["phone"] = "1099999999", ["country_id"] = egypt.Id, ["code"] = "1" })).Status.Should().Be(HttpStatusCode.NotFound);

        var pending = await AccountAsync(NextPhone("1012"), u => (u.IsActive, u.PhoneVerifiedAt, u.VerifiedCode) = (false, null, "8001"), phoneCode: "20");
        var verified = await AccountAsync(NextPhone("1012"), u => u.ResetCode = "8002", phoneCode: "20");
        async Task<JsonNode> Check(User user, string code)
        {
            var (status, body) = await api.PostAsync("/api/provider/check_code", new JsonObject { ["phone"] = user.Phone, ["country_id"] = egypt.Id, ["code"] = code });
            status.Should().Be(HttpStatusCode.OK);
            return body;
        }

        var first = await Check(pending, "8001");
        (first["message"]!.GetValue<string>(), first["is_active"]!.GetValue<bool>()).Should().Be(("The entered code is correct", false), "Q-03 (F404): Laravel printed the raw key, the en file lacked it");
        (await Check(verified, "8002"))["is_active"]!.GetValue<bool>().Should().BeTrue();
        (await Check(verified, "8002"))["message"]!.GetValue<string>().Should().Be("The entered code is correct");
        await AccountAsync(NextPhone(), u => u.ResetCode = "8003");
        (await Check(verified, "8003"))["message"]!.GetValue<string>().Should().Be("first verify your account data");
        await AccountAsync(NextPhone(), u => (u.IsActive, u.PhoneVerifiedAt, u.VerifiedCode) = (false, null, "8004"));
        (await Check(pending, "8004"))["is_active"]!.GetValue<bool>().Should().BeTrue("a wrong code answers first_verify_account");
    }

    [Fact]
    public async Task Reset_password_activates_resets_or_silently_ignores_and_refuses_the_same_password()
    {
        var saudi = await CountryAsync("966");
        JsonObject Body(User user, string code, string password) => new() { ["phone"] = user.Phone, ["country_id"] = saudi.Id, ["code"] = code, ["password"] = password };

        var pending = await AccountAsync(NextPhone(), u => (u.IsActive, u.PhoneVerifiedAt, u.VerifiedCode) = (false, null, "9001"));
        (await api.PostAsync("/api/provider/reset_password", Body(pending, "9001", "Fresh123!"))).Status.Should().Be(HttpStatusCode.OK);
        await using (var db = api.CreateContext())
        {
            var user = await db.Users.FirstAsync(u => u.Id == pending.Id, Ct);
            (user.IsActive, user.VerifiedCode, user.PhoneVerifiedAt is not null, LaravelPasswordHasher.Check("Fresh123!", user.Password)).Should().Be((true, (string?)null, true, true));
        }

        var stranger = await AccountAsync(NextPhone(), u => (u.IsActive, u.PhoneVerifiedAt, u.VerifiedCode) = (false, null, "9005"));
        await AccountAsync(NextPhone(), u => (u.IsActive, u.PhoneVerifiedAt, u.VerifiedCode) = (false, null, "9006"));
        (await api.PostAsync("/api/provider/reset_password", Body(stranger, "9006", "Fresh123!"))).Status.Should().Be(HttpStatusCode.OK, "an unverified account with another's code changes nothing");
        await using (var db = api.CreateContext())
        {
            var user = await db.Users.FirstAsync(u => u.Id == stranger.Id, Ct);
            (user.IsActive, user.VerifiedCode, LaravelPasswordHasher.Check(Password, user.Password)).Should().Be((false, "9005", true));
        }

        var verified = await AccountAsync(NextPhone(), u => u.ResetCode = "9002");
        (await api.PostAsync("/api/provider/reset_password", Body(verified, "9002", Password))).Body["message"]!.GetValue<string>().Should().Be("please try new password");
        await AccountAsync(NextPhone(), u => u.ResetCode = "9003");
        (await api.PostAsync("/api/provider/reset_password", Body(verified, "9003", "Other123!"))).Status.Should().Be(HttpStatusCode.OK, "a code of another account changes nothing");
        await using (var db = api.CreateContext())
        {
            LaravelPasswordHasher.Check(Password, (await db.Users.FirstAsync(u => u.Id == verified.Id, Ct)).Password).Should().BeTrue();
        }

        (await api.PostAsync("/api/provider/reset_password", Body(verified, "9002", "Other123!"))).Status.Should().Be(HttpStatusCode.OK);
        await using (var db = api.CreateContext())
        {
            var user = await db.Users.FirstAsync(u => u.Id == verified.Id, Ct);
            (user.ResetCode, LaravelPasswordHasher.Check("Other123!", user.Password)).Should().Be(((string?)null, true));
        }

        var client = await AccountAsync(NextPhone(), u => (u.AccountType, u.ResetCode) = (AccountTypes.Client, "9004"));
        (await api.PostAsync("/api/provider/reset_password", Body(client, "9004", "Other123!"))).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Login_walks_laravels_branch_order()
    {
        var incomplete = await AccountAsync(NextPhone());
        var (status, body) = await api.PostAsync("/api/provider/login", LoginBody(incomplete));
        status.Should().Be(HttpStatusCode.Forbidden);
        (body["message"]!.GetValue<string>(), body["register_complete_step"]!.GetValue<long>()).Should().Be(("please, complete your register", 1));

        var stepOne = await AccountAsync(NextPhone(), store: p => p.RegisterCompleteStep = 1);
        (await api.PostAsync("/api/provider/login", LoginBody(stepOne))).Body["register_complete_step"]!.GetValue<long>().Should().Be(1);

        var inactive = await AccountAsync(NextPhone(), u => u.IsActive = false, store: _ => { });
        (await api.PostAsync("/api/provider/login", LoginBody(inactive))).Body["message"]!.GetValue<string>().Should().Be("The account is not activated");

        var banned = await AccountAsync(NextPhone(), u => (u.IsBanned, u.BanReason) = (true, "Fraud"), store: _ => { });
        var (bannedStatus, bannedBody) = await api.PostAsync("/api/provider/login", LoginBody(banned));
        bannedStatus.Should().Be(HttpStatusCode.Forbidden);
        bannedBody["is_ban"]!.GetValue<bool>().Should().BeTrue();
        bannedBody["message"]!.GetValue<string>().Should().Contain("Fraud");

        var staff = await AccountAsync(NextPhone(), u => u.AccountType = AccountTypes.Staff, store: _ => { });
        var (staffStatus, staffBody) = await api.PostAsync("/api/provider/login", LoginBody(staff));
        staffStatus.Should().Be(HttpStatusCode.OK);
        (staffBody["status"]!.GetValue<string>(), staffBody["data"]).Should().Be(("fail", (JsonNode?)null));

        (await api.PostAsync("/api/provider/login", LoginBody(banned, "Wrong123!"))).Status.Should().Be((HttpStatusCode)402);
        var (zero, zeroBody) = await api.PostAsync("/api/provider/login", new JsonObject { ["phone"] = "0", ["password"] = "x", ["device_token"] = "d", ["type"] = "ios" });
        zero.Should().Be(HttpStatusCode.UnprocessableEntity);
        zeroBody["errors"]!["phone"]![0]!.GetValue<string>().Should().Be("Please, enter a valid email");
        var noUsers = new JsonObject { ["phone"] = incomplete.Phone, ["password"] = "x", ["country_id"] = await BareCountryAsync("882"), ["device_token"] = "d", ["type"] = "ios" };
        (await api.PostAsync("/api/provider/login", noUsers)).Body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("phone_code");
    }

    [Fact]
    public async Task Login_success_updates_the_store_wallet_device_and_prints_the_provider_resources()
    {
        var (parent, child, _, _) = await CategoriesAsync();
        var user = await AccountAsync(NextPhone(), u => (u.Locale, u.Email) = ("en", "mail" + u.Phone + "@ewan.test"), store: p => (p.Lat, p.Lng, p.LocationDescription, p.ImageFile, p.IsOpen) = (24.1m, 46.1m, "Old HQ", "shop.png", false));
        await using (var db = api.CreateContext())
        {
            db.ProviderCategories.AddRange(new ProviderCategory { ProviderUserId = user.Id, CategoryId = parent }, new ProviderCategory { ProviderUserId = user.Id, CategoryId = child });
            await db.SaveChangesAsync(Ct);
        }

        var body = LoginBody(user);
        body["lat"] = "24.55555";
        body["location_description"] = null;
        var (status, answer) = await api.PostAsync("/api/provider/login", body);

        status.Should().Be(HttpStatusCode.OK);
        var data = answer["data"]!;
        data.AsObject().Select(p => p.Key).Should().Equal("id", "full_name", "email", "phone_code", "phone", "avatar", "country", "token", "is_pay_his_arrears",
            "is_allow_notification", "categories", "provider_data");
        data["is_pay_his_arrears"]!.GetValue<bool>().Should().BeFalse("a new wallet holds 0, which is not above the minimum 0");
        data["categories"]!.AsArray().Should().ContainSingle().Which!["id"]!.GetValue<long>().Should().Be(parent);
        var store = data["provider_data"]!;
        (store["lat"]!.GetValue<double>(), store["lng"]!.GetValue<double>(), store["location_description"], store["is_open"]!.GetValue<bool>())
            .Should().Be((24.5556, 46.1, (JsonNode?)null, false), "only the sent keys update; a sent null clears");
        store["image"]!.GetValue<string>().Should().EndWith("/images/providers/shop.png");
        (store["country"], store["city"], store["district"]).Should().Be(((JsonNode?)null, (JsonNode?)null, (JsonNode?)null));
        await using (var db = api.CreateContext())
        {
            var stored = await db.Users.FirstAsync(u => u.Id == user.Id, Ct);
            (stored.Locale, stored.LastLoginAt is not null).Should().Be(("en", true), "no locale sent keeps the account's (S-026 decision 1)");
            (await db.Wallets.CountAsync(w => w.UserId == user.Id, Ct)).Should().Be(1);
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE wallets SET balance = 50 WHERE user_id = {user.Id}", Ct);
        }

        body = LoginBody(user);
        body["locale"] = "ar";
        body["lng"] = "46.2";
        var (_, again) = await api.PostAsync("/api/provider/login", body);
        again["data"]!["is_pay_his_arrears"]!.GetValue<bool>().Should().BeTrue();
        again["data"]!["provider_data"]!["is_pay_his_arrears"]!.GetValue<bool>().Should().BeTrue();
        again["data"]!["provider_data"]!["lat"]!.GetValue<double>().Should().Be(24.5556);
        await using (var db = api.CreateContext())
        {
            (await db.Users.FirstAsync(u => u.Id == user.Id, Ct)).Locale.Should().Be("ar");
            (await db.Wallets.CountAsync(w => w.UserId == user.Id, Ct)).Should().Be(1, "the existing wallet is reused");
        }

        // An email that starts with digits has intval() != 0, so LoginRequest applies the phone rules to it (Laravel quirk).
        (await api.PostAsync("/api/provider/login", new JsonObject { ["phone"] = user.Phone + "@ewan.test", ["password"] = Password, ["country_id"] = user.CountryId, ["device_token"] = "d", ["type"] = "ios" }))
            .Body["errors"]!["phone"]![0]!.GetValue<string>().Should().Be("The phone must be a number.");
        var (byEmail, emailAnswer) = await api.PostAsync("/api/provider/login", new JsonObject { ["phone"] = user.Email, ["password"] = Password, ["device_token"] = "mail-device", ["type"] = "ios" });
        byEmail.Should().Be(HttpStatusCode.OK);
        emailAnswer["data"]!["id"]!.GetValue<long>().Should().Be(user.Id);
    }

    [Fact]
    public async Task Second_step_validates_creates_the_store_links_parents_and_updates_in_place()
    {
        var (parent, child, otherChild, root) = await CategoriesAsync();
        var user = await AccountAsync(NextPhone());
        var token = await IncompleteTokenAsync(user);
        (await api.PostAsync("/api/provider/second_step_for_register", new JsonObject(), token)).Status.Should().Be(HttpStatusCode.NotFound);

        var invalid = await StoreBody(user.Phone, 0);
        invalid["category_ids"] = new JsonArray("abc", 999999);
        invalid["city_id"] = 999999;
        invalid["district_id"] = 999999;
        var (rejected, errors) = await api.PostAsync("/api/provider/second_step_for_register", invalid, token);
        rejected.Should().Be(HttpStatusCode.UnprocessableEntity);
        errors["errors"]!.AsObject().Select(e => e.Key).Should().Equal(["city_id", "district_id", "category_ids.0", "category_ids.1"], "expanded wildcard rules run last, as in Laravel");

        var (status, body) = await api.PostAsync("/api/provider/second_step_for_register", await StoreBody(user.Phone, child, root), token);
        status.Should().Be(HttpStatusCode.OK);
        var store = body["data"]!["provider_data"]!;
        (store["lat"], store["location_instruction"], store["is_open"]!.GetValue<bool>()).Should().Be(((JsonNode?)null, (JsonNode?)null, true));
        store["image"]!.GetValue<string>().Should().EndWith("/dashboardAssets/images/backgrounds/avatar.jpg");
        await using (var db = api.CreateContext())
        {
            (await db.ProviderCategories.Where(pc => pc.ProviderUserId == user.Id).Select(pc => pc.CategoryId).OrderBy(id => id).ToListAsync(Ct))
                .Should().BeEquivalentTo([parent, child, root]);
            (await db.Providers.FirstAsync(p => p.UserId == user.Id, Ct)).RegisterCompleteStep.Should().Be(2);
            (await db.Users.FirstAsync(u => u.Id == user.Id, Ct)).IsActive.Should().BeFalse("a new store waits for an admin (Q-02 E6)");
        }

        // The admin activates it; a later step 2 (in place) leaves it active.
        await api.SqlAsync($"UPDATE users SET is_active = 1 WHERE id = {user.Id}");
        var repeat = await StoreBody(NextPhone(), otherChild);
        repeat["is_open"] = "0";
        repeat["lat"] = 24.5;
        repeat["lng"] = "46.5";
        repeat["location_instruction"] = "Gate 9";
        repeat["location_description"] = "New HQ";
        (await api.PostAsync("/api/provider/second_step_for_register", repeat, token)).Status.Should().Be(HttpStatusCode.OK);
        await using (var db = api.CreateContext())
        {
            var provider = await db.Providers.SingleAsync(p => p.UserId == user.Id, Ct);
            (provider.Phone, provider.IsOpen, provider.Lat, provider.LocationInstruction).Should().Be((repeat["phone"]!.GetValue<string>(), false, 24.5m, "Gate 9"));
            var otherParent = await db.Categories.Where(c => c.Id == otherChild).Select(c => c.ParentId!.Value).FirstAsync(Ct);
            (await db.ProviderCategories.Where(pc => pc.ProviderUserId == user.Id).Select(pc => pc.CategoryId).ToListAsync(Ct))
                .Should().BeEquivalentTo(new[] { parent, root, otherChild, otherParent }.Distinct(), "the chosen sub is replaced; parents stay");
            (await db.Wallets.CountAsync(w => w.UserId == user.Id, Ct)).Should().Be(1);
        }
    }

    [Fact]
    public async Task Second_step_stores_the_uploaded_image()
    {
        var (_, child, _, _) = await CategoriesAsync();
        var user = await AccountAsync(NextPhone());
        var token = await IncompleteTokenAsync(user);
        var fields = (await StoreBody(user.Phone)).Where(p => p.Key != "category_ids").Select(p => (p.Key, p.Value!.ToString())).Append(("category_ids[]", child.ToString(CultureInfo.InvariantCulture)));
        var (status, body) = await api.PostFormAsync("/api/provider/second_step_for_register", fields, "image", token);

        status.Should().Be(HttpStatusCode.OK);
        await using var db = api.CreateContext();
        var image = (await db.Providers.FirstAsync(p => p.UserId == user.Id, Ct)).ImageFile;
        File.Exists(Path.Combine(api.StorageRoot, "public", "images", "providers", image!)).Should().BeTrue();
        body["data"]!["provider_data"]!["image"]!.GetValue<string>().Should().EndWith("/images/providers/" + image);
    }

    [Fact]
    public async Task Logout_removes_only_the_named_device_and_revokes_the_token()
    {
        var user = await AccountAsync(NextPhone(), store: _ => { });
        var (_, login) = await api.PostAsync("/api/provider/login", LoginBody(user, device: "logout-device"));
        var token = login["data"]!["token"]!.GetValue<string>();

        var (rejected, errors) = await api.PostAsync("/api/provider/logout", new JsonObject { ["device_token"] = "unknown", ["type"] = "web" }, token);
        rejected.Should().Be(HttpStatusCode.UnprocessableEntity);
        errors["errors"]!.AsObject().Select(e => e.Key).Should().Equal("device_token", "type");

        (await api.PostAsync("/api/provider/logout", new JsonObject(), token)).Status.Should().Be(HttpStatusCode.OK);
        await using (var db = api.CreateContext())
        {
            (await db.Devices.AnyAsync(d => d.UserId == user.Id && d.DeviceToken == "logout-device", Ct)).Should().BeTrue("no device named, none removed");
            (await db.Users.FirstAsync(u => u.Id == user.Id, Ct)).LastLoginAt.Should().BeNull();
        }

        (await api.PostAsync("/api/provider/logout", new JsonObject(), token)).Status.Should().Be(HttpStatusCode.Unauthorized);
        var (_, second) = await api.PostAsync("/api/provider/login", LoginBody(user, device: "logout-device"));
        (await api.PostAsync("/api/provider/logout", new JsonObject { ["device_token"] = "logout-device", ["type"] = "android" }, second["data"]!["token"]!.GetValue<string>()))
            .Status.Should().Be(HttpStatusCode.OK);
        await using (var db = api.CreateContext())
        {
            (await db.Devices.AnyAsync(d => d.UserId == user.Id && d.DeviceToken == "logout-device", Ct)).Should().BeFalse();
        }
    }
}
