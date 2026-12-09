using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Ewan.Application.Identity;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Auth;

/// <summary>
/// S-026 behaviour the seed-agnostic goldens cannot reach: guest merges, SMS on/off and failures, the 403 login branches,
/// rollbacks, logout revocation, and the reset/check-code corner cases.
/// </summary>
[Trait("Category", "S026")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class ClientAuthEndpointTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string Password = "Secret1!";
    private static int _phone = 100;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string NextPhone() => "513" + Interlocked.Increment(ref _phone).ToString("D6", CultureInfo.InvariantCulture);

    private async Task<Country> SaudiAsync()
    {
        await using var db = api.CreateContext();
        return await db.Countries.FirstAsync(c => c.PhoneCode == "966", Ct);
    }

    private async Task<User> ClientAsync(string phone, Action<User>? arrange = null)
    {
        var saudi = await SaudiAsync();
        await using var db = api.CreateContext();
        var user = new User
        {
            FullName = "Client " + phone,
            Email = phone + "@ewan.test",
            PhoneCode = "966",
            Phone = phone,
            Password = LaravelPasswordHasher.Hash(Password),
            IsActive = true,
            PhoneVerifiedAt = DateTime.UtcNow,
            CountryId = saudi.Id,
            Locale = "ar",
        };
        arrange?.Invoke(user);
        db.Users.Add(user);
        await db.SaveChangesAsync(Ct);
        return user;
    }

    private async Task<User> UserAsync(long id)
    {
        await using var db = api.CreateContext();
        return await db.Users.AsNoTracking().FirstAsync(u => u.Id == id, Ct);
    }

    private async Task<JsonObject> LoginBody(string phone, string? password = null, string device = "device-a") => new()
    {
        ["phone"] = phone,
        ["password"] = password ?? Password,
        ["country_id"] = (await SaudiAsync()).Id,
        ["device_token"] = device,
        ["type"] = "android",
    };

    [Fact]
    public async Task Register_stores_the_client_location_avatar_wallet_and_code()
    {
        var phone = NextPhone();
        var saudi = await SaudiAsync();
        var (status, body) = await api.PostFormAsync("/api/client/register",
        [
            ("full_name", "Avatar Client"), ("email", phone + "@ewan.test"), ("password", "secret1"), ("country_id", saudi.Id.ToString(CultureInfo.InvariantCulture)),
            ("phone", "0" + phone), ("lat", "24.712345678"), ("lng", "46.6"), ("location_description", "Riyadh home"),
        ], "avatar");

        status.Should().Be(HttpStatusCode.OK);
        body["dev_message"]!.GetValue<long>().Should().Be(1111);
        await using var db = api.CreateContext();
        var user = await db.Users.FirstAsync(u => u.Phone == phone, Ct);
        (user.AccountType, user.PhoneCode, user.CountryId, user.IsActive, user.VerifiedCode).Should().Be((AccountTypes.Client, "966", saudi.Id, false, "1111"));
        (user.Lat, user.Lng, user.LocationDescription).Should().Be((24.7123, 46.6, "Riyadh home"), "FLOAT(8,4) keeps four decimals");
        user.AvatarFile.Should().NotBeNullOrEmpty();
        File.Exists(Path.Combine(api.StorageRoot, "public", "images", "user", user.AvatarFile!)).Should().BeTrue();
        LaravelPasswordHasher.Check("secret1", user.Password).Should().BeTrue();
        (await db.Wallets.CountAsync(w => w.UserId == user.Id, Ct)).Should().Be(1);
    }

    [Fact]
    public async Task Register_failure_rolls_back_and_answers_laravels_fail_body()
    {
        var phone = NextPhone();
        // The wallet insert fails after the user insert (a missing table), as any exception inside Laravel's try does.
        await api.SqlAsync("RENAME TABLE wallets TO wallets_s026");
        try
        {
            var (status, body) = await api.PostAsync("/api/client/register", new JsonObject
            {
                ["full_name"] = "Rollback",
                ["email"] = phone + "@ewan.test",
                ["password"] = "secret1",
                ["country_id"] = (await SaudiAsync()).Id,
                ["phone"] = phone,
            });

            status.Should().Be(HttpStatusCode.UnprocessableEntity);
            body.ToJsonString().Should().Be("""{"status":"fail","data":null,"message":"register failed , please try again"}""");
            await using var db = api.CreateContext();
            (await db.Users.AnyAsync(u => u.Phone == phone, Ct)).Should().BeFalse("the user insert is rolled back with the wallet");
        }
        finally
        {
            await api.SqlAsync("RENAME TABLE wallets_s026 TO wallets");
        }
    }

    [Fact]
    public async Task Sms_on_sends_random_codes_and_resend_still_stores_1111()
    {
        var phone = NextPhone();
        await api.SettingAsync("use_sms_service", "enable");
        try
        {
            var (_, registered) = await api.PostAsync("/api/client/register", new JsonObject
            {
                ["full_name"] = "Sms Client",
                ["email"] = phone + "@ewan.test",
                ["password"] = Password,
                ["country_id"] = (await SaudiAsync()).Id,
                ["phone"] = phone,
            });
            var code = registered["dev_message"]!.GetValue<long>();
            code.Should().BeInRange(1111, 9999);
            var user = await api.CreateContext().Users.FirstAsync(u => u.Phone == phone, Ct);
            user.VerifiedCode.Should().Be(code.ToString(CultureInfo.InvariantCulture));
            api.Sms.Sent.Should().NotContain(s => s.Mobile == phone, "register does not text (the call is commented out in Laravel)");

            var (status, login) = await api.PostAsync("/api/client/login", await LoginBody(phone));
            status.Should().Be(HttpStatusCode.Forbidden);
            var loginCode = login["dev_message"]!.GetValue<long>();
            api.Sms.Sent.Should().Contain((phone, "كود التحقق لمشروع ايوان القصيم هو " + loginCode));
            (await UserAsync(user.Id)).VerifiedCode.Should().Be(loginCode.ToString(CultureInfo.InvariantCulture));

            var (_, resent) = await api.PostAsync("/api/client/resend_code", new JsonObject { ["phone"] = phone, ["country_id"] = (await SaudiAsync()).Id });
            resent["dev_message"]!.GetValue<string>().Should().Be("1111");
            (await UserAsync(user.Id)).VerifiedCode.Should().Be("1111");
        }
        finally
        {
            await api.SettingAsync("use_sms_service", null);
        }
    }

    [Fact]
    public async Task Email_verification_skips_the_resend_and_echoes_the_stored_code()
    {
        var user = await ClientAsync(NextPhone(), u => u.VerifiedCode = "4321");
        await api.SettingAsync("verification_type", "email");
        try
        {
            var (status, body) = await api.PostAsync("/api/client/resend_code", new JsonObject { ["phone"] = user.Phone, ["country_id"] = (await SaudiAsync()).Id });

            status.Should().Be(HttpStatusCode.OK);
            body["dev_message"]!.GetValue<string>().Should().Be("4321");
            api.Sms.Sent.Should().NotContain(s => s.Mobile == user.Phone);
        }
        finally
        {
            await api.SettingAsync("verification_type", null);
        }
    }

    [Fact]
    public async Task Sms_failures_answer_422_and_edit_number_rolls_back()
    {
        var verified = await ClientAsync(NextPhone());
        var unverified = await ClientAsync(NextPhone(), u => (u.PhoneVerifiedAt, u.IsActive, u.VerifiedCode) = (null, false, "1111"));
        var saudi = (await SaudiAsync()).Id;
        var newPhone = NextPhone();
        api.Sms.Failing[verified.Phone] = true;
        api.Sms.Failing[unverified.Phone] = true;
        api.Sms.Failing[newPhone] = true;

        var (status, body) = await api.PostAsync("/api/client/forgot_password", new JsonObject { ["phone"] = verified.Phone, ["country_id"] = saudi });
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        body.ToJsonString().Should().Be("""{"status":"fail","message":"The data was not saved, please try again","data":null}""");
        (await UserAsync(verified.Id)).ResetCode.Should().Be("1111", "the code is stored before the SMS is sent");

        (status, body) = await api.PostAsync("/api/client/resend_code", new JsonObject { ["phone"] = unverified.Phone, ["country_id"] = saudi });
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        body["message"]!.GetValue<string>().Should().Be("The data was not saved, please try again");

        (status, body) = await api.PostAsync("/api/client/edit_number", new JsonObject
        {
            ["old_country_id"] = saudi,
            ["old_phone"] = unverified.Phone,
            ["country_id"] = saudi,
            ["phone"] = newPhone,
        });
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        body.ToJsonString().Should().Be("""{"status":"fail","data":null,"message":"register failed , please try again"}""");
        (await UserAsync(unverified.Id)).Phone.Should().Be(unverified.Phone, "the phone change is rolled back");
    }

    [Fact]
    public async Task Edit_number_resolves_the_rule_code_from_the_country_when_none_is_sent()
    {
        var user = await ClientAsync(NextPhone(), u => (u.PhoneVerifiedAt, u.IsActive, u.VerifiedCode) = (null, false, "1111"));
        var saudi = (await SaudiAsync()).Id;

        var (status, body) = await api.PostAsync("/api/client/edit_number", new JsonObject
        {
            ["old_country_id"] = saudi,
            ["old_phone"] = user.Phone,
            ["country_id"] = saudi,
            ["phone"] = "51234",
        });
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        body["errors"]!["phone"]![0]!.GetValue<string>().Should().Be("The phone must be exactly 9 digits for Saudi Arabia.");

        var newPhone = NextPhone();
        (status, body) = await api.PostAsync("/api/client/edit_number", new JsonObject
        {
            ["old_country_id"] = saudi,
            ["old_phone"] = user.Phone,
            ["country_id"] = saudi,
            ["phone"] = newPhone,
        });
        status.Should().Be(HttpStatusCode.OK);
        body["dev_message"]!.GetValue<string>().Should().Be("1111");
        var changed = await UserAsync(user.Id);
        (changed.Phone, changed.PhoneCode, changed.CountryId).Should().Be((newPhone, "966", saudi));
    }

    [Fact]
    public async Task Login_answers_each_403_branch_like_laravel()
    {
        var provider = await ClientAsync(NextPhone(), u => u.AccountType = AccountTypes.Provider);
        var inactive = await ClientAsync(NextPhone(), u => u.IsActive = false);
        var banned = await ClientAsync(NextPhone(), u => (u.IsBanned, u.BanReason) = (true, "spam"));

        var (status, body) = await api.PostAsync("/api/client/login", await LoginBody(provider.Phone));
        status.Should().Be(HttpStatusCode.Forbidden);
        body.ToJsonString().Should().Be("""{"status":"fail","data":null,"message":"These credentials do not match our registered data.","is_active":true,"is_ban":false}""");

        (status, body) = await api.PostAsync("/api/client/login", await LoginBody(inactive.Phone));
        status.Should().Be(HttpStatusCode.Forbidden);
        body.ToJsonString().Should().Be("""{"status":"fail","data":null,"message":"The account is not activated","is_active":false,"is_ban":false}""");

        (status, body) = await api.PostAsync("/api/client/login", await LoginBody(banned.Phone));
        status.Should().Be(HttpStatusCode.Forbidden);
        body.ToJsonString().Should().Be("""{"status":"fail","data":null,"message":"The account is banned by admin spam","is_active":true,"is_ban":true}""");

        (status, body) = await api.PostAsync("/api/client/login", await LoginBody(banned.Phone, "Wrong-pass1"));
        status.Should().Be((HttpStatusCode)402);
        body.ToJsonString().Should().Be("""{"status":"fail","data":null,"is_active":false,"is_ban":false,"message":"These credentials do not match our registered data."}""");

        (status, _) = await api.PostAsync("/api/client/login", await LoginBody("599999998"));
        status.Should().Be(HttpStatusCode.UnprocessableEntity, "an unknown phone fails exists:users,phone");

        var (byEmail, emailBody) = await api.PostAsync("/api/client/login", await LoginBody("nobody-login@ewan.test"));
        (byEmail, emailBody["errors"]?["phone"]).Should().Match<(HttpStatusCode, JsonNode?)>(r => r.Item1 == HttpStatusCode.UnprocessableEntity && r.Item2 != null,
            "an email in phone is checked with exists:users,email");
    }

    [Fact]
    public async Task Login_keeps_the_locale_unless_sent_reuses_devices_and_creates_a_missing_wallet()
    {
        var user = await ClientAsync(NextPhone());

        var (status, body) = await api.PostAsync("/api/client/login", await LoginBody(user.Phone));
        status.Should().Be(HttpStatusCode.OK);
        body["data"]!["token"]!.GetValue<string>().Should().NotBeEmpty();
        var stored = await UserAsync(user.Id);
        stored.Locale.Should().Be("ar", "S-026 decision 1: an absent locale keeps the account's");
        stored.LastLoginAt.Should().NotBeNull();

        var withLocale = await LoginBody(user.Phone);
        withLocale["locale"] = "en";
        await api.PostAsync("/api/client/login", withLocale);
        (await UserAsync(user.Id)).Locale.Should().Be("en");

        await using var db = api.CreateContext();
        (await db.Devices.CountAsync(d => d.UserId == user.Id, Ct)).Should().Be(1, "devices()->firstOrCreate");
        (await db.Wallets.CountAsync(w => w.UserId == user.Id, Ct)).Should().Be(1, "Wallet::firstOrCreate");

        // S-026 decision 2: a device token is unique on the new schema, so a second account on the same phone takes the row over.
        var token = "shared-" + user.Phone;
        await api.PostAsync("/api/client/login", await LoginBody(user.Phone, device: token));
        var next = await ClientAsync(NextPhone());
        var shared = await LoginBody(next.Phone, device: token);
        shared["type"] = "ios";
        (await api.PostAsync("/api/client/login", shared)).Status.Should().Be(HttpStatusCode.OK);
        var device = await db.Devices.AsNoTracking().SingleAsync(d => d.DeviceToken == token, Ct);
        (device.UserId, device.Type).Should().Be((next.Id, "ios"));
    }

    [Fact]
    public async Task Logout_deletes_the_device_clears_last_login_and_revokes_the_token()
    {
        var user = await ClientAsync(NextPhone());
        var (_, login) = await api.PostAsync("/api/client/login", await LoginBody(user.Phone, device: "logout-device"));
        var token = login["data"]!["token"]!.GetValue<string>();

        var (status, body) = await api.PostAsync("/api/client/logout", new JsonObject { ["device_token"] = "logout-device", ["type"] = "android" }, token);

        status.Should().Be(HttpStatusCode.OK);
        body.ToJsonString().Should().Be("""{"status":"success","data":null,"message":"signed out successfully"}""");
        await using var db = api.CreateContext();
        (await db.Devices.AnyAsync(d => d.UserId == user.Id, Ct)).Should().BeFalse();
        (await UserAsync(user.Id)).LastLoginAt.Should().BeNull();
        (await api.PostAsync("/api/client/logout", null, token)).Status.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Reset_password_verifies_unverified_accounts_and_ignores_a_code_that_matches_no_branch()
    {
        var saudi = (await SaudiAsync()).Id;
        var unverified = await ClientAsync(NextPhone(), u => (u.PhoneVerifiedAt, u.IsActive, u.VerifiedCode) = (null, false, "2468"));
        var (status, _) = await api.PostAsync("/api/client/reset_password", new JsonObject
        {
            ["phone"] = unverified.Phone,
            ["country_id"] = saudi,
            ["code"] = 2468,
            ["password"] = "Changed1!",
        });
        status.Should().Be(HttpStatusCode.OK);
        var verified = await UserAsync(unverified.Id);
        (verified.IsActive, verified.VerifiedCode, verified.PhoneVerifiedAt is null).Should().Be((true, null, false));
        LaravelPasswordHasher.Check("Changed1!", verified.Password).Should().BeTrue();

        // A verified account whose reset code differs: the code exists on another account, so validation passes.
        await ClientAsync(NextPhone(), u => u.ResetCode = "7777");
        var other = await ClientAsync(NextPhone(), u => u.ResetCode = "8888");
        (status, var body) = await api.PostAsync("/api/client/reset_password", new JsonObject
        {
            ["phone"] = other.Phone,
            ["country_id"] = saudi,
            ["code"] = "7777",
            ["password"] = "Changed1!",
        });
        status.Should().Be(HttpStatusCode.OK);
        body["message"]!.GetValue<string>().Should().Be("password changed successfully");
        var untouched = await UserAsync(other.Id);
        (untouched.ResetCode, LaravelPasswordHasher.Check(Password, untouched.Password)).Should().Be(("8888", true), "Laravel updates nothing and still answers success");

        (status, body) = await api.PostAsync("/api/client/reset_password", new JsonObject
        {
            ["phone"] = other.Phone,
            ["country_id"] = saudi,
            ["code"] = "8888",
            ["password"] = Password,
        });
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        body.ToJsonString().Should().Be("""{"status":"fail","message":"please try new password","data":null}""");
    }

    [Fact]
    public async Task Check_code_answers_first_verify_account_for_a_code_of_another_account()
    {
        await ClientAsync(NextPhone(), u => u.ResetCode = "5555");
        var user = await ClientAsync(NextPhone(), u => u.ResetCode = "6666");

        var (status, body) = await api.PostAsync("/api/client/check_code", new JsonObject
        {
            ["phone"] = user.Phone,
            ["country_id"] = (await SaudiAsync()).Id,
            ["code"] = "5555",
        });

        status.Should().Be(HttpStatusCode.OK);
        body.ToJsonString().Should().Be("""{"status":"success","data":null,"message":"first verify your account data","is_active":true}""");

        (status, body) = await api.PostAsync("/api/client/check_code", new JsonObject { ["phone"] = user.Phone, ["country_id"] = (await SaudiAsync()).Id, ["code"] = 6666 });
        body.ToJsonString().Should().Be("""{"status":"success","data":null,"message":"The entered code is correct","is_active":true}""");

        var unverified = await ClientAsync(NextPhone(), u => (u.PhoneVerifiedAt, u.IsActive, u.VerifiedCode) = (null, false, "4545"));
        await ClientAsync(NextPhone(), u => (u.PhoneVerifiedAt, u.IsActive, u.VerifiedCode) = (null, false, "5656"));
        var saudi = (await SaudiAsync()).Id;
        (status, body) = await api.PostAsync("/api/client/check_code", new JsonObject { ["phone"] = unverified.Phone, ["country_id"] = saudi, ["code"] = "5656" });
        body["message"]!.GetValue<string>().Should().Be("first verify your account data", "an unverified account with another account's code");
        (_, body) = await api.PostAsync("/api/client/check_code", new JsonObject { ["phone"] = unverified.Phone, ["country_id"] = saudi, ["code"] = "4545" });
        body.ToJsonString().Should().Be("""{"status":"success","data":null,"message":"The entered code is correct","is_active":false}""");
        (status, _) = await api.PostAsync("/api/client/check_code", new JsonObject { ["phone"] = "598765431", ["country_id"] = saudi, ["code"] = "1" });
        status.Should().Be(HttpStatusCode.NotFound, "CheckCodeRequest::rules() runs firstOrFail on the phone");

        (status, _) = await api.PostAsync("/api/client/reset_password", new JsonObject
        {
            ["phone"] = unverified.Phone,
            ["country_id"] = saudi,
            ["code"] = "5656",
            ["password"] = "Changed1!",
        });
        status.Should().Be(HttpStatusCode.OK);
        var untouched = await UserAsync(unverified.Id);
        (untouched.VerifiedCode, untouched.PhoneVerifiedAt).Should().Be(("4545", (DateTime?)null), "no branch matched, nothing changes");
    }

    [Fact]
    public async Task Verify_merges_guest_favourites_and_the_guest_cart_capped_at_stock()
    {
        var guest = "guest-" + Guid.NewGuid().ToString("N");
        var user = await ClientAsync(NextPhone(), u => (u.PhoneVerifiedAt, u.IsActive, u.VerifiedCode) = (null, false, "1111"));
        await using var db = api.CreateContext();
        var listing = await db.ProviderListings.Include(l => l.Variants).Where(l => l.Variants.Count >= 2).OrderBy(l => l.Id).FirstAsync(Ct);
        var (first, second) = (listing.Variants[0], listing.Variants[1]);
        db.Favourites.AddRange(
            new Favourite { GuestToken = guest, ProviderListingVariantId = first.Id },
            new Favourite { GuestToken = guest, ProviderListingVariantId = second.Id },
            new Favourite { UserId = user.Id, ProviderListingVariantId = second.Id });
        var guestCart = new Cart { GuestToken = guest };
        guestCart.Items.Add(new CartItem { ProviderListingVariantId = first.Id, Quantity = first.Quantity + 5 });
        guestCart.Items.Add(new CartItem { ProviderListingVariantId = second.Id, Quantity = 1 });
        var userCart = new Cart { UserId = user.Id };
        userCart.Items.Add(new CartItem { ProviderListingVariantId = second.Id, Quantity = 1 });
        db.Carts.AddRange(guestCart, userCart);
        await db.SaveChangesAsync(Ct);

        var (status, body) = await api.PostAsync("/api/client/verify", new JsonObject
        {
            ["phone"] = user.Phone,
            ["phone_code"] = "966",
            ["country_id"] = (await SaudiAsync()).Id,
            ["code"] = "1111",
            ["device_token"] = "merge-device",
            ["type"] = "ios",
            ["guest_token"] = guest,
        });

        status.Should().Be(HttpStatusCode.OK);
        body["data"]!["token"]!.GetValue<string>().Should().NotBeEmpty();
        await using var check = api.CreateContext();
        (await check.Favourites.Where(f => f.UserId == user.Id).Select(f => f.ProviderListingVariantId).OrderBy(v => v).ToListAsync(Ct))
            .Should().Equal(new[] { first.Id, second.Id }.Order(), "the duplicate guest favourite is deleted, the other moved");
        (await check.Favourites.AnyAsync(f => f.GuestToken == guest, Ct)).Should().BeFalse();
        (await check.Carts.AnyAsync(c => c.GuestToken == guest, Ct)).Should().BeFalse();
        var items = await check.Carts.Where(c => c.UserId == user.Id).SelectMany(c => c.Items).ToDictionaryAsync(i => i.ProviderListingVariantId, i => i.Quantity, Ct);
        items.Should().Equal(new Dictionary<long, int> { [first.Id] = first.Quantity, [second.Id] = Math.Min(2, second.Quantity) });
    }

    [Fact]
    public async Task Login_drops_a_guest_cart_of_another_provider_and_creates_a_cart_when_the_user_has_none()
    {
        await using var db = api.CreateContext();
        var listings = await db.ProviderListings.Include(l => l.Variants).Where(l => l.Variants.Count >= 1).OrderBy(l => l.Id).ToListAsync(Ct);
        var mine = listings[0];
        var theirs = listings.First(l => l.ProviderUserId != mine.ProviderUserId);

        var holder = await ClientAsync(NextPhone());
        var guest = "guest-" + Guid.NewGuid().ToString("N");
        var userCart = new Cart { UserId = holder.Id };
        userCart.Items.Add(new CartItem { ProviderListingVariantId = mine.Variants[0].Id, Quantity = 1 });
        var guestCart = new Cart { GuestToken = guest };
        guestCart.Items.Add(new CartItem { ProviderListingVariantId = theirs.Variants[0].Id, Quantity = 1 });
        db.Carts.AddRange(userCart, guestCart);

        var full = await ClientAsync(NextPhone());
        var fullCart = new Cart { UserId = full.Id };
        fullCart.Items.Add(new CartItem { ProviderListingVariantId = mine.Variants[0].Id, Quantity = 1 });
        var emptyGuest = "guest-" + Guid.NewGuid().ToString("N");
        db.Carts.AddRange(fullCart, new Cart { GuestToken = emptyGuest });

        var fresh = await ClientAsync(NextPhone());
        var freshGuest = "guest-" + Guid.NewGuid().ToString("N");
        var freshCart = new Cart { GuestToken = freshGuest };
        freshCart.Items.Add(new CartItem { ProviderListingVariantId = theirs.Variants[0].Id, Quantity = 1 });
        db.Carts.Add(freshCart);
        await db.SaveChangesAsync(Ct);

        var body = await LoginBody(holder.Phone);
        body["guest_token"] = guest;
        (await api.PostAsync("/api/client/login", body)).Status.Should().Be(HttpStatusCode.OK);
        body = await LoginBody(fresh.Phone);
        body["guest_token"] = freshGuest;
        (await api.PostAsync("/api/client/login", body)).Status.Should().Be(HttpStatusCode.OK);
        body = await LoginBody(full.Phone);
        body["guest_token"] = emptyGuest;
        (await api.PostAsync("/api/client/login", body)).Status.Should().Be(HttpStatusCode.OK);
        body["guest_token"] = "no-such-guest";
        (await api.PostAsync("/api/client/login", body)).Status.Should().Be(HttpStatusCode.OK);

        await using var check = api.CreateContext();
        (await check.Carts.AnyAsync(c => c.GuestToken == guest || c.GuestToken == freshGuest || c.GuestToken == emptyGuest, Ct)).Should().BeFalse();
        (await check.Carts.Where(c => c.UserId == full.Id).SelectMany(c => c.Items).CountAsync(Ct)).Should().Be(1, "an empty guest cart has no provider and is dropped");
        (await check.Carts.Where(c => c.UserId == holder.Id).SelectMany(c => c.Items).Select(i => i.ProviderListingVariantId).ToListAsync(Ct))
            .Should().Equal(mine.Variants[0].Id);
        (await check.Carts.Where(c => c.UserId == fresh.Id).SelectMany(c => c.Items).Select(i => i.ProviderListingVariantId).ToListAsync(Ct))
            .Should().Equal(theirs.Variants[0].Id);
    }

    [Fact]
    public async Task Lookups_after_validation_answer_404_like_firstOrFail()
    {
        var saudi = (await SaudiAsync()).Id;
        await ClientAsync(NextPhone(), u => (u.PhoneVerifiedAt, u.IsActive, u.VerifiedCode) = (null, false, "3333"));
        var unverified = await ClientAsync(NextPhone(), u => (u.PhoneVerifiedAt, u.IsActive, u.VerifiedCode) = (null, false, "1212"));
        var provider = await ClientAsync(NextPhone(), u => u.AccountType = AccountTypes.Provider);
        Country egypt;
        await using (var db = api.CreateContext())
        {
            egypt = await db.Countries.FirstOrDefaultAsync(c => c.PhoneCode == "20", Ct) ?? db.Countries.Add(new Country { PhoneCode = "20" }).Entity;
            await db.SaveChangesAsync(Ct);
        }

        await ClientAsync("10" + NextPhone()[1..], u => (u.PhoneCode, u.CountryId) = ("20", egypt.Id));

        (await api.PostAsync("/api/client/verify", new JsonObject
        {
            ["phone"] = unverified.Phone,
            ["phone_code"] = "966",
            ["country_id"] = saudi,
            ["code"] = "3333",
            ["device_token"] = "x404",
            ["type"] = "ios",
        })).Status.Should().Be(HttpStatusCode.NotFound, "the code exists on another account only");
        (await api.PostAsync("/api/client/resend_code", new JsonObject { ["phone"] = unverified.Phone, ["country_id"] = egypt.Id }))
            .Status.Should().Be(HttpStatusCode.NotFound, "the phone and the code exist, but not together");
        (await api.PostAsync("/api/client/forgot_password", new JsonObject { ["phone"] = provider.Phone, ["country_id"] = saudi }))
            .Status.Should().Be(HttpStatusCode.NotFound, "forgot_password looks up clients only");
        (await api.PostAsync("/api/client/reset_password", new JsonObject { ["phone"] = "598765432", ["country_id"] = saudi, ["code"] = "1", ["password"] = "x" }))
            .Status.Should().Be(HttpStatusCode.NotFound, "ResetPasswordRequest::rules() runs firstOrFail before validating");

        var (status, body) = await api.PostAsync("/api/client/check_code", new JsonObject { ["phone"] = unverified.Phone, ["country_id"] = 999999, ["code"] = "1212" });
        status.Should().Be(HttpStatusCode.UnprocessableEntity, "an unknown country gives no phone code, so the phone does not exist under it");
        body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("country_id", "phone");

        (status, body) = await api.PostAsync("/api/client/forgot_password", new JsonObject { ["phone"] = provider.Phone, ["country_id"] = "abc" });
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("country_id");
        (status, body) = await api.PostAsync("/api/client/login", new JsonObject { ["phone"] = "0", ["password"] = "x", ["device_token"] = "d", ["type"] = "ios" });
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        body["errors"]!["phone"]![0]!.GetValue<string>().Should().Be("The phone must be a valid email address.", "a falsy identifier is neither normalised nor typed: email mode");
    }

    [Fact]
    public async Task Verify_keeps_existing_devices_and_moves_or_adds_a_sent_token_without_a_type()
    {
        var saudi = (await SaudiAsync()).Id;
        async Task<User> Unverified(string device)
        {
            var user = await ClientAsync(NextPhone(), u => (u.PhoneVerifiedAt, u.IsActive, u.VerifiedCode) = (null, false, "1111"));
            await using var db = api.CreateContext();
            db.Devices.Add(new Device { UserId = user.Id, DeviceToken = device, Type = "android" });
            await db.SaveChangesAsync(Ct);
            return user;
        }

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var first = await Unverified("own-1-" + suffix);
        var second = await Unverified("own-2-" + suffix);
        var third = await Unverified("own-3-" + suffix);
        JsonObject Body(User user) => new() { ["phone"] = user.Phone, ["phone_code"] = "966", ["country_id"] = saudi, ["code"] = 1111 };

        (await api.PostAsync("/api/client/verify", Body(first))).Status.Should().Be(HttpStatusCode.OK, "device fields are nullable once the account has a device");
        var moving = Body(second);
        moving["device_token"] = "own-1-" + suffix;
        (await api.PostAsync("/api/client/verify", moving)).Status.Should().Be(HttpStatusCode.OK);
        var adding = Body(third);
        adding["device_token"] = "new-3-" + suffix;
        (await api.PostAsync("/api/client/verify", adding)).Status.Should().Be(HttpStatusCode.OK);

        await using var check = api.CreateContext();
        var devices = await check.Devices.Where(d => d.DeviceToken.EndsWith(suffix)).ToDictionaryAsync(d => d.DeviceToken, d => (d.UserId, d.Type), Ct);
        devices.Should().Equal(new Dictionary<string, (long, string)>
        {
            ["own-1-" + suffix] = (second.Id, "android"),
            ["own-2-" + suffix] = (second.Id, "android"),
            ["own-3-" + suffix] = (third.Id, "android"),
            ["new-3-" + suffix] = (third.Id, ""),
        });
    }
}
