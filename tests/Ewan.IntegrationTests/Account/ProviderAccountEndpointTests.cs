using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Ewan.Application.Identity;
using Ewan.Domain.Model;
using Ewan.Infrastructure.Seeding;
using Ewan.IntegrationTests.Auth;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Account;

/// <summary>
/// S-029 behaviour the seed-agnostic goldens cannot reach: counts against seeded orders, profile and store updates with
/// files, nulls, phone-code fallbacks and category replacement, the duplicate provider phone and the store-less account.
/// </summary>
[Trait("Category", "S029")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class ProviderAccountEndpointTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string Password = "Secret12!";
    private static int _phone = 100;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string NextPhone(string prefix = "515") => prefix + Interlocked.Increment(ref _phone).ToString("D6", CultureInfo.InvariantCulture);

    private async Task<Country> CountryAsync(string phoneCode)
    {
        await using var db = api.CreateContext();
        return await db.Countries.FirstAsync(c => c.PhoneCode == phoneCode, Ct);
    }

    private async Task<(User User, string Token)> ProviderAsync(bool store = true, Action<User>? arrange = null, Action<Provider>? arrangeStore = null)
    {
        var saudi = await CountryAsync("966");
        var phone = NextPhone();
        var user = new User
        {
            AccountType = AccountTypes.Provider,
            FullName = "Provider " + phone,
            Email = "p" + phone + "@ewan.test",
            PhoneCode = "966",
            Phone = phone,
            Password = LaravelPasswordHasher.Hash(Password),
            IsActive = true,
            PhoneVerifiedAt = DateTime.UtcNow,
            CountryId = saudi.Id,
        };
        arrange?.Invoke(user);
        if (store)
        {
            var provider = new Provider { StoreName = "Store " + phone, Email = "s" + phone + "@ewan.test", PhoneCode = "966", Phone = phone, RegisterCompleteStep = 2 };
            arrangeStore?.Invoke(provider);
            user.Provider = provider;
        }

        await using (var db = api.CreateContext())
        {
            db.Users.Add(user);
            await db.SaveChangesAsync(Ct);
        }

        return (user, await TokenAsync(user.Phone, Password, user.CountryId!.Value));
    }

    /// <summary>Login answers a token in <c>data.token</c> (complete store) or <c>token</c> (step 1).</summary>
    private async Task<string> TokenAsync(string phone, string password, long countryId)
    {
        var (_, body) = await api.PostAsync("/api/provider/login", new JsonObject
        {
            ["phone"] = phone,
            ["password"] = password,
            ["country_id"] = countryId,
            ["device_token"] = "acct-" + phone,
            ["type"] = "android",
        });
        return (body["data"]?["token"] ?? body["token"])!.GetValue<string>();
    }

    private async Task<(long Parent, long Child, long OtherChild)> CategoriesAsync()
    {
        await using var db = api.CreateContext();
        var children = await db.Categories.Where(c => c.ParentId != null).OrderBy(c => c.Id).ToListAsync(Ct);
        var other = children.First(c => c.ParentId != children[0].ParentId);
        return (children[0].ParentId!.Value, children[0].Id, other.Id);
    }

    [Fact]
    public async Task Counts_report_all_notifications_and_pending_orders()
    {
        long providerId;
        await using (var db = api.CreateContext())
        {
            providerId = await db.Orders.Where(o => o.Status == "pending").GroupBy(o => o.ProviderUserId).Select(g => g.Key).FirstAsync(Ct);
            db.Notifications.Add(new Notification { Uuid = Guid.NewGuid(), UserId = providerId, Type = "test", Data = "{}", ReadAt = DateTime.UtcNow });
            await db.SaveChangesAsync(Ct);
        }

        long notifications, pending;
        User provider;
        await using (var db = api.CreateContext())
        {
            provider = await db.Users.FirstAsync(u => u.Id == providerId, Ct);
            notifications = await db.Notifications.LongCountAsync(n => n.UserId == providerId, Ct);
            pending = await db.Orders.LongCountAsync(o => o.ProviderUserId == providerId && o.Status == "pending", Ct);
        }

        var token = await TokenAsync(provider.Phone, SimulationSeeder.DemoPassword, provider.CountryId!.Value);
        var (status, body) = await api.SendAsync(HttpMethod.Get, "/api/provider/count_of_values", token: token);

        status.Should().Be(HttpStatusCode.OK);
        (body["data"]!["count_of_notification"]!.GetValue<long>(), body["data"]!["count_of_new_orders"]!.GetValue<long>()).Should().Be((notifications, pending));
        pending.Should().BePositive();
    }

    [Fact]
    public async Task A_store_less_account_has_a_null_store_and_the_store_routes_fail()
    {
        var (_, token) = await ProviderAsync(store: false);
        var (status, body) = await api.SendAsync(HttpMethod.Get, "/api/provider/profile", token: token);
        status.Should().Be(HttpStatusCode.OK);
        body["data"]!["provider_data"].Should().BeNull();
        (await api.SendAsync(HttpMethod.Get, "/api/provider/provider_data", token: token)).Status.Should().Be(HttpStatusCode.InternalServerError);
        (await api.PostAsync("/api/provider/provider_data", new JsonObject { ["store_name"] = "Nope" }, token)).Status.Should().Be(HttpStatusCode.InternalServerError);
    }

    [Fact]
    public async Task Profile_update_writes_sent_columns_clears_nulls_and_replaces_the_avatar()
    {
        var (user, token) = await ProviderAsync(arrange: u => u.AvatarFile = "old-avatar.png");
        var oldFile = Path.Combine(api.StorageRoot, "public", "images", "user", "old-avatar.png");
        Directory.CreateDirectory(Path.GetDirectoryName(oldFile)!);
        await File.WriteAllBytesAsync(oldFile, [1], Ct);
        var egypt = await CountryAsync("20");

        var (status, body) = await api.PostFormAsync("/api/provider/profile",
            [("full_name", "Renamed Provider"), ("country_id", egypt.Id.ToString(CultureInfo.InvariantCulture)), ("phone", "01012345678"), ("device_token", "profile-device"), ("type", "ios")],
            "avatar", token);

        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        await using (var db = api.CreateContext())
        {
            var stored = await db.Users.FirstAsync(u => u.Id == user.Id, Ct);
            (stored.FullName, stored.Phone, stored.PhoneCode, stored.CountryId).Should().Be(("Renamed Provider", "1012345678", "966", egypt.Id),
                "the phone code is not derived from the country here; the rule falls back to the country's code (Egypt: 10 digits)");
            stored.AvatarFile.Should().NotBe("old-avatar.png");
            File.Exists(oldFile).Should().BeFalse("the replaced avatar is deleted");
            (await db.Devices.AnyAsync(d => d.UserId == user.Id && d.DeviceToken == "profile-device", Ct)).Should().BeTrue();
        }

        var (cleared, _) = await api.PostAsync("/api/provider/profile", new JsonObject
        {
            ["full_name"] = null,
            ["email"] = null,
            ["phone_code"] = null,
            ["phone"] = null,
            ["country_id"] = null,
        }, token);
        cleared.Should().Be(HttpStatusCode.OK);
        await using (var db = api.CreateContext())
        {
            var stored = await db.Users.FirstAsync(u => u.Id == user.Id, Ct);
            (stored.FullName, stored.Email, stored.PhoneCode, stored.Phone, stored.CountryId).Should().Be(("", (string?)null, "", "", (long?)null),
                "the non-strict connection stores '' for a null in a NOT NULL column");
        }
    }

    [Fact]
    public async Task Profile_update_rejects_taken_values_and_unknown_ids()
    {
        var (other, _) = await ProviderAsync();
        var (user, token) = await ProviderAsync();
        var (status, body) = await api.PostAsync("/api/provider/profile", new JsonObject
        {
            ["email"] = other.Email,
            ["phone_code"] = "966",
            ["phone"] = other.Phone,
            ["country_id"] = "abc",
            ["category_id"] = new JsonArray("abc", 999999),
        }, token);
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("email", "phone", "country_id", "category_id.0", "category_id.1");

        var (own, _) = await api.PostAsync("/api/provider/profile", new JsonObject { ["email"] = user.Email, ["phone_code"] = "966", ["phone"] = user.Phone }, token);
        own.Should().Be(HttpStatusCode.OK, "the account's own email and phone are ignored");
    }

    [Fact]
    public async Task Store_update_writes_sent_columns_answers_sent_coordinates_raw_and_replaces_categories()
    {
        var (parent, child, otherChild) = await CategoriesAsync();
        var (user, token) = await ProviderAsync(arrangeStore: p => (p.ImageFile, p.Lat, p.LocationInstruction) = ("old-shop.png", 20m, "Gate"));
        await using (var db = api.CreateContext())
        {
            db.ProviderCategories.AddRange(new ProviderCategory { ProviderUserId = user.Id, CategoryId = parent }, new ProviderCategory { ProviderUserId = user.Id, CategoryId = child });
            await db.SaveChangesAsync(Ct);
        }

        var oldFile = Path.Combine(api.StorageRoot, "public", "images", "providers", "old-shop.png");
        Directory.CreateDirectory(Path.GetDirectoryName(oldFile)!);
        await File.WriteAllBytesAsync(oldFile, [1], Ct);
        var saudi = await CountryAsync("966");
        int city, district;
        await using (var db = api.CreateContext())
        {
            city = (int)await db.Cities.Where(c => c.CountryId == saudi.Id).Select(c => c.Id).FirstAsync(Ct);
            district = (int)await db.Districts.Where(d => d.CityId == city).Select(d => d.Id).FirstAsync(Ct);
        }

        var (status, body) = await api.PostFormAsync("/api/provider/provider_data",
        [
            ("store_name", "Form Store"), ("country_id", saudi.Id.ToString(CultureInfo.InvariantCulture)), ("city_id", city.ToString(CultureInfo.InvariantCulture)),
            ("district_id", district.ToString(CultureInfo.InvariantCulture)), ("lat", "24.71234567"), ("is_open", "0"), ("email", "form" + user.Phone + "@ewan.test"),
            ("phone", "05" + user.Phone[1..] + "9"), ("location_description", "Form HQ"), ("category_id[]", otherChild.ToString(CultureInfo.InvariantCulture)),
        ], "image", token);

        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        var data = body["data"]!;
        data["lat"]!.GetValue<string>().Should().Be("24.71234567", "a sent coordinate prints as sent");
        data["lng"].Should().BeNull("an unsent coordinate prints the stored value");
        File.Exists(oldFile).Should().BeFalse("the replaced image is deleted");
        await using (var db = api.CreateContext())
        {
            var store = await db.Providers.FirstAsync(p => p.UserId == user.Id, Ct);
            (store.StoreName, store.Lat, store.IsOpen, store.LocationInstruction, store.CityId).Should().Be(("Form Store", 24.7123m, false, "Gate", (long?)city));
            store.ImageFile.Should().NotBe("old-shop.png");
            var otherParent = await db.Categories.Where(c => c.Id == otherChild).Select(c => c.ParentId!.Value).FirstAsync(Ct);
            (await db.ProviderCategories.Where(pc => pc.ProviderUserId == user.Id).Select(pc => pc.CategoryId).ToListAsync(Ct))
                .Should().BeEquivalentTo([otherChild, otherParent], "every previous link is replaced");
        }

        var (_, json) = await api.PostAsync("/api/provider/provider_data", new JsonObject { ["lng"] = 46.65, ["is_open"] = null, ["store_name"] = null, ["location_description"] = null, ["category_id"] = new JsonArray() }, token);
        (json["data"]!["lng"]!.GetValue<double>(), json["data"]!["lat"]!.GetValue<double>(), json["data"]!["is_open"]!.GetValue<bool>()).Should().Be((46.65, 24.7123, false));
        await using (var db = api.CreateContext())
        {
            (await db.Providers.FirstAsync(p => p.UserId == user.Id, Ct)).StoreName.Should().BeNull();
            (await db.ProviderCategories.CountAsync(pc => pc.ProviderUserId == user.Id, Ct)).Should().Be(2, "an empty list leaves the links alone");
        }

        var (_, cleared) = await api.PostAsync("/api/provider/provider_data", new JsonObject { ["lat"] = null }, token);
        cleared["data"]!["lat"].Should().BeNull("a sent null clears the coordinate and echoes null");
        await using (var db = api.CreateContext())
        {
            (await db.Providers.FirstAsync(p => p.UserId == user.Id, Ct)).Lat.Should().BeNull();
        }
    }

    [Fact]
    public async Task Store_update_keeps_the_store_phone_code_without_a_known_country_and_rejects_taken_values()
    {
        var (other, _) = await ProviderAsync();
        var (user, token) = await ProviderAsync(arrangeStore: p => p.PhoneCode = "20");
        await using (var db = api.CreateContext())
        {
            await db.Providers.Where(p => p.UserId == other.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.Phone, "5150000099").SetProperty(p => p.PhoneCode, "20"), Ct);
        }

        var otherEmail = "s" + other.Phone + "@ewan.test";
        var (status, body) = await api.PostAsync("/api/provider/provider_data", new JsonObject
        {
            ["email"] = otherEmail,
            ["phone"] = "5150000099",
            ["country_id"] = 999999,
            ["city_id"] = "abc",
            ["district_id"] = 999999,
            ["category_id"] = new JsonArray(999999),
        }, token);
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("country_id", "city_id", "district_id", "email", "phone", "category_id.0");

        var (ok, _) = await api.PostAsync("/api/provider/provider_data", new JsonObject { ["phone"] = "5150000098", ["email"] = "s" + user.Phone + "@ewan.test" }, token);
        ok.Should().Be(HttpStatusCode.OK);
        await using (var db = api.CreateContext())
        {
            var store = await db.Providers.FirstAsync(p => p.UserId == user.Id, Ct);
            (store.Phone, store.PhoneCode).Should().Be(("5150000098", "20"), "no country sent: the store keeps its code");
        }
    }

    [Fact]
    public async Task Add_phone_refuses_a_phone_another_provider_holds()
    {
        var (_, token) = await ProviderAsync();
        var holder = NextPhone("1012");
        await ProviderAsync(arrange: u => u.Phone = holder);
        var (status, body) = await api.PostAsync("/api/provider/add_phone", new JsonObject { ["phone"] = holder, ["phone_code"] = "966" }, token);
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        body["message"]!.GetValue<string>().Should().Be("Phone number used before");
    }
}
