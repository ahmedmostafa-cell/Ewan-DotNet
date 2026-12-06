using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Ewan.Application.Identity;
using Ewan.Application.Localization;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Auth;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Account;

/// <summary>
/// S-027 behaviour the seed-agnostic goldens cannot reach: avatar replacement, counts over real carts/notifications, the
/// soft delete (decision 1), the orders FK (decision 2), foreign addresses, and the null <c>is_default</c> 422.
/// </summary>
[Trait("Category", "S027")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class ClientAccountEndpointTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string Password = "Secret1!";
    private static int _phone = 100;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string NextPhone() => "514" + Interlocked.Increment(ref _phone).ToString("D6", CultureInfo.InvariantCulture);

    private async Task<(User User, string Token)> ClientAsync()
    {
        await using var db = api.CreateContext();
        var saudi = await db.Countries.FirstAsync(c => c.PhoneCode == "966", Ct);
        var phone = NextPhone();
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
        };
        db.Users.Add(user);
        await db.SaveChangesAsync(Ct);
        var (status, body) = await api.PostAsync("/api/client/login", new JsonObject
        {
            ["phone"] = phone,
            ["password"] = Password,
            ["country_id"] = saudi.Id,
            ["device_token"] = "acct-login-" + phone,
            ["type"] = "android",
        });
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        return (user, body["data"]!["token"]!.GetValue<string>());
    }

    private async Task<User> UserAsync(long id)
    {
        await using var db = api.CreateContext();
        return await db.Users.IgnoreQueryFilters().AsNoTracking().FirstAsync(u => u.Id == id, Ct);
    }

    private async Task<JsonObject> AddressBody(string? isDefault = "1")
    {
        await using var db = api.CreateContext();
        var saudi = await db.Countries.FirstAsync(c => c.PhoneCode == "966", Ct);
        var city = await db.Cities.FirstAsync(c => c.CountryId == saudi.Id, Ct);
        return new JsonObject
        {
            ["lat"] = "24.71234567",
            ["lng"] = "46.6",
            ["is_default"] = isDefault,
            ["full_name"] = "Home",
            ["country_id"] = saudi.Id,
            ["city_id"] = city.Id,
            ["phone_code"] = "966",
            ["phone"] = "0" + NextPhone(),
        };
    }

    [Fact]
    public async Task Profile_update_replaces_the_avatar_file_and_nulls_unsent_coordinates()
    {
        var (user, token) = await ClientAsync();
        var (first, firstBody) = await api.PostFormAsync("/api/client/profile", [("lat", "24.712345678"), ("lng", "46.6"), ("location_description", "Olaya")], "avatar", token);
        first.Should().Be(HttpStatusCode.OK, firstBody.ToJsonString());
        var oldFile = (await UserAsync(user.Id)).AvatarFile!;
        var folder = Path.Combine(api.StorageRoot, "public", "images", "user");
        File.Exists(Path.Combine(folder, oldFile)).Should().BeTrue();
        (firstBody["data"]!["lat"]!.GetValue<double>(), firstBody["data"]!["location_description"]!.GetValue<string>()).Should().Be((24.7123, "Olaya"));

        var (second, body) = await api.PostFormAsync("/api/client/profile", [("full_name", "Renamed Client"), ("device_token", "acct-it-" + user.Id), ("type", "ios")], "avatar", token);

        second.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        var stored = await UserAsync(user.Id);
        (stored.FullName, stored.Lat, stored.Lng, stored.LocationDescription).Should().Be(("Renamed Client", (double?)null, (double?)null, (string?)null));
        stored.AvatarFile.Should().NotBe(oldFile);
        File.Exists(Path.Combine(folder, oldFile)).Should().BeFalse("UserObserver deletes the replaced avatar");
        File.Exists(Path.Combine(folder, stored.AvatarFile!)).Should().BeTrue();
        body["data"]!["token"]!.GetValue<string>().Should().NotBe(token);
        await using var db = api.CreateContext();
        (await db.Devices.SingleAsync(d => d.DeviceToken == "acct-it-" + user.Id, Ct)).UserId.Should().Be(user.Id);

        var (json, numbers) = await api.PostAsync("/api/client/profile", new JsonObject { ["lat"] = 24.5, ["lng"] = 0 }, token);
        json.Should().Be(HttpStatusCode.OK, numbers.ToJsonString());
        var zeroed = await UserAsync(user.Id);
        (zeroed.Lat, zeroed.Lng, zeroed.LocationDescription).Should().Be((24.5, (double?)null, (string?)null), "a JSON 0 is PHP-null for `!= null`");

        (await api.PostAsync("/api/client/profile", new JsonObject { ["email"] = "renamed-" + user.Id + "@ewan.test" }, token)).Status.Should().Be(HttpStatusCode.OK);
        (await UserAsync(user.Id)).Email.Should().Be("renamed-" + user.Id + "@ewan.test");
        (await api.PostAsync("/api/client/profile", new JsonObject { ["full_name"] = null, ["email"] = null }, token)).Status.Should().Be(HttpStatusCode.OK);
        var cleared = await UserAsync(user.Id);
        (cleared.FullName, cleared.Email).Should().Be(("", (string?)null), "update() writes a sent null");
    }

    [Fact]
    public async Task Profile_update_rolls_back_and_answers_422_when_saving_fails()
    {
        var (user, token) = await ClientAsync();
        await api.SqlAsync("RENAME TABLE devices TO devices_s027");
        try
        {
            var (status, body) = await api.PostAsync("/api/client/profile", new JsonObject { ["full_name"] = "Never Saved", ["device_token"] = "x-" + user.Id }, token);

            status.Should().Be(HttpStatusCode.UnprocessableEntity);
            body.ToJsonString().Should().Be("""{"status":"fail","data":null,"message":"The data was not saved, please try again"}""");
        }
        finally
        {
            await api.SqlAsync("RENAME TABLE devices_s027 TO devices");
        }

        (await UserAsync(user.Id)).FullName.Should().Be(user.FullName);
    }

    [Fact]
    public async Task Notification_toggle_flips_and_answers_the_new_value()
    {
        var (user, token) = await ClientAsync();
        var (_, off) = await api.PostAsync("/api/client/is_allow_notification", token: token);
        var (_, on) = await api.PostAsync("/api/client/is_allow_notification", token: token);

        (off["data"]!["is_allow_notification"]!.GetValue<bool>(), on["data"]!["is_allow_notification"]!.GetValue<bool>()).Should().Be((false, true));
        (await UserAsync(user.Id)).IsAllowNotification.Should().BeTrue();
    }

    [Fact]
    public async Task Count_of_values_sums_the_first_cart_and_counts_every_notification()
    {
        var (user, token) = await ClientAsync();
        var (_, empty) = await api.SendAsync(HttpMethod.Get, "/api/client/count_of_values", token: token);
        empty["data"]!.ToJsonString().Should().Be("""{"count_of_cart":0,"count_of_notification":0}""");

        await using (var db = api.CreateContext())
        {
            var variants = await db.ProviderListingVariants.OrderBy(v => v.Id).Take(2).ToListAsync(Ct);
            var cart = new Cart { UserId = user.Id };
            cart.Items.Add(new CartItem { ProviderListingVariantId = variants[0].Id, Quantity = 2 });
            cart.Items.Add(new CartItem { ProviderListingVariantId = variants[1].Id, Quantity = 3 });
            db.Carts.Add(cart);
            db.Notifications.AddRange(
                new Notification { Uuid = Guid.NewGuid(), UserId = user.Id, Type = "order", Data = "{}" },
                new Notification { Uuid = Guid.NewGuid(), UserId = user.Id, Type = "order", Data = "{}", ReadAt = DateTime.UtcNow });
            await db.SaveChangesAsync(Ct);
        }

        var (status, body) = await api.SendAsync(HttpMethod.Get, "/api/client/count_of_values", token: token);

        status.Should().Be(HttpStatusCode.OK);
        body.ToJsonString().Should().Be("""{"status":"success","data":{"count_of_cart":5,"count_of_notification":2},"message":""}""");
    }

    [Fact]
    public async Task Verify_phone_moves_the_user_to_the_new_number_and_country()
    {
        var (user, token) = await ClientAsync();
        var phone = "01" + NextPhone(); // 10 digits once the leading 0 goes
        (await api.PostAsync("/api/client/add_phone", new JsonObject { ["phone"] = phone, ["phone_code"] = "20" }, token)).Status.Should().Be(HttpStatusCode.OK);
        (await api.PostAsync("/api/client/add_phone", new JsonObject { ["phone"] = phone, ["phone_code"] = "20" }, token)).Status.Should().Be(HttpStatusCode.OK, "updateOrCreate");
        await using (var db = api.CreateContext())
        {
            (await db.PhoneChangeRequests.CountAsync(r => r.UserId == user.Id, Ct)).Should().Be(1);
        }

        var (status, body) = await api.PostAsync("/api/client/verify_phone", new JsonObject { ["phone"] = phone, ["phone_code"] = "20", ["code"] = 1111 }, token);

        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        var stored = await UserAsync(user.Id);
        await using var check = api.CreateContext();
        var egypt = await check.Countries.FirstAsync(c => c.PhoneCode == "20", Ct);
        (stored.Phone, stored.PhoneCode, stored.CountryId).Should().Be((phone[1..], "20", (long?)egypt.Id));
        (await check.PhoneChangeRequests.AnyAsync(r => r.UserId == user.Id, Ct)).Should().BeFalse();
        var (_, other) = await ClientAsync();
        var (taken, refused) = await api.PostAsync("/api/client/add_phone", new JsonObject { ["phone"] = phone, ["phone_code"] = "20" }, other);
        (taken, refused["message"]!.GetValue<string>()).Should().Be((HttpStatusCode.UnprocessableEntity, LaravelTranslator.Default.Get("api.messages.phone_used_before", "en")));
    }

    [Fact]
    public async Task Delete_my_account_soft_deletes_removes_devices_and_frees_the_phone()
    {
        var (user, token) = await ClientAsync();
        await using (var db = api.CreateContext())
        {
            db.Devices.Add(new Device { UserId = user.Id, DeviceToken = "del-" + user.Id, Type = "android" });
            await db.SaveChangesAsync(Ct);
        }

        var (status, body) = await api.SendAsync(HttpMethod.Delete, "/api/client/delete_my_account", token: token);

        status.Should().Be(HttpStatusCode.OK);
        body.ToJsonString().Should().Be(new JsonObject
        {
            ["data"] = null,
            ["status"] = "success",
            ["message"] = LaravelTranslator.Default.Get("api.messages.deleted_successfully", "en"),
        }.ToJsonString());
        (await UserAsync(user.Id)).DeletedAt.Should().NotBeNull();
        await using var check = api.CreateContext();
        (await check.Devices.AnyAsync(d => d.UserId == user.Id, Ct)).Should().BeFalse();
        (await api.SendAsync(HttpMethod.Get, "/api/client/profile", token: token)).Status.Should().Be(HttpStatusCode.Unauthorized);
        var (_, register) = await api.PostAsync("/api/client/register", new JsonObject
        {
            ["full_name"] = "Second Life",
            ["email"] = user.Email,
            ["password"] = "secret1",
            ["country_id"] = user.CountryId,
            ["phone"] = user.Phone,
        });
        register["status"]!.GetValue<string>().Should().Be("success", "the soft-deleted account no longer holds the phone and email");
    }

    [Fact]
    public async Task Deleting_an_address_an_order_uses_sets_the_order_address_null()
    {
        await using var db = api.CreateContext();
        var rule = await db.Database.SqlQueryRaw<string>(
            "SELECT DELETE_RULE AS Value FROM information_schema.REFERENTIAL_CONSTRAINTS WHERE CONSTRAINT_SCHEMA = DATABASE() AND CONSTRAINT_NAME = 'FK_orders_addresses_address_id'")
            .SingleAsync(Ct);

        rule.Should().Be("SET NULL");
    }

    [Fact]
    public async Task Addresses_of_another_user_answer_404_after_validation()
    {
        var (_, owner) = await ClientAsync();
        var (_, stranger) = await ClientAsync();
        var (_, created) = await api.PostAsync("/api/client/addresses", await AddressBody(), owner);
        var id = created["data"]!["id"]!.GetValue<long>();
        var path = "/api/client/addresses/" + id;

        (await api.SendAsync(HttpMethod.Get, path, token: stranger)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendAsync(HttpMethod.Put, path, new JsonObject { ["is_default"] = "9" }, stranger)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await api.SendAsync(HttpMethod.Put, path, new JsonObject { ["is_default"] = "0" }, stranger)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.PostAsync(path + "/is_default", new JsonObject { ["is_default"] = "1" }, stranger)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendAsync(HttpMethod.Delete, path, token: stranger)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendAsync(HttpMethod.Get, path + "x", token: owner)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendAsync(HttpMethod.Get, path, token: owner)).Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Default_address_moves_and_a_null_is_default_clears_it()
    {
        var (user, token) = await ClientAsync();
        var (_, first) = await api.PostAsync("/api/client/addresses", await AddressBody(), token);
        var (_, second) = await api.PostAsync("/api/client/addresses", await AddressBody("0"), token);
        var (a1, a2) = (first["data"]!["id"]!.GetValue<long>(), second["data"]!["id"]!.GetValue<long>());
        first["data"]!["lat"]!.GetValue<double>().Should().Be(24.71234567, "store answers the unrefreshed model");

        var (moved, body) = await api.PostAsync($"/api/client/addresses/{a2}/is_default", new JsonObject { ["is_default"] = "1" }, token);
        moved.Should().Be(HttpStatusCode.OK);
        (body["data"]!["is_default"]!.GetValue<bool>(), body["data"]!["lat"]!.GetValue<double>()).Should().Be((true, 24.7123));

        var (keep, _) = await api.PostAsync($"/api/client/addresses/{a2}/is_default", new JsonObject(), token);
        keep.Should().Be(HttpStatusCode.OK);
        await using var db = api.CreateContext();
        (await db.Addresses.Where(a => a.UserId == user.Id).OrderBy(a => a.Id).Select(a => a.IsDefault).ToListAsync(Ct)).Should().Equal(false, true);
        var (nullDefault, cleared) = await api.PostAsync($"/api/client/addresses/{a2}/is_default", new JsonObject { ["is_default"] = null }, token);

        nullDefault.Should().Be(HttpStatusCode.OK);
        cleared["data"]!["is_default"]!.GetValue<bool>().Should().BeFalse("a null reaches the column as 0");

        var (updated, refreshed) = await api.SendAsync(HttpMethod.Put, $"/api/client/addresses/{a1}", new JsonObject { ["lng"] = "46.123456", ["is_default"] = "1" }, token);
        updated.Should().Be(HttpStatusCode.OK);
        (refreshed["data"]!["lng"]!.GetValue<double>(), refreshed["data"]!["is_default"]!.GetValue<bool>()).Should().Be((46.1235, true));
        (await db.Addresses.Where(a => a.UserId == user.Id).OrderBy(a => a.Id).Select(a => a.IsDefault).ToListAsync(Ct)).Should().Equal(true, false);

        var (unset, noLat) = await api.SendAsync(HttpMethod.Put, $"/api/client/addresses/{a1}", new JsonObject { ["lat"] = null }, token);
        unset.Should().Be(HttpStatusCode.OK);
        noLat["data"]!["lat"].Should().BeNull();
        var badCountry = await AddressBody();
        badCountry["country_id"] = "abc";
        (await api.PostAsync("/api/client/addresses", badCountry, token)).Body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("country_id");

        var (deleted, list) = await api.SendAsync(HttpMethod.Delete, $"/api/client/addresses/{a2}", token: token);
        deleted.Should().Be(HttpStatusCode.OK);
        list["data"]!.AsArray().Select(a => a!["id"]!.GetValue<long>()).Should().Equal(a1);
    }

    [Fact]
    public async Task Address_without_country_or_city_prints_null_resources()
    {
        var (user, token) = await ClientAsync();
        await using (var db = api.CreateContext())
        {
            db.Addresses.Add(new Address { UserId = user.Id, FullName = "Bare", Lat = 0m });
            await db.SaveChangesAsync(Ct);
        }

        var (status, body) = await api.SendAsync(HttpMethod.Get, "/api/client/addresses", token: token);

        status.Should().Be(HttpStatusCode.OK);
        var address = body["data"]![0]!;
        (address["country"], address["city"], address["lat"], address["lng"], address["desc"]).Should().Be(((JsonNode?)null, (JsonNode?)null, (JsonNode?)null, (JsonNode?)null, (JsonNode?)null));
    }
}
