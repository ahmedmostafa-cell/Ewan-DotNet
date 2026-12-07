using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Ewan.Application.Identity;
using Ewan.Domain.Model;
using Ewan.Infrastructure.Seeding;
using Ewan.IntegrationTests.Auth;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Coupons;

/// <summary>S-042: the dashboard coupon CRUD, the client coupon list and <c>check_coupon</c>.</summary>
[Trait("Category", "S042")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class CouponEndpointTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string D = "/api/dashboard/coupon";
    private static int _sequence = 600;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<string> AdminAsync()
    {
        var (_, body) = await api.PostAsync("/api/dashboard/login", new JsonObject { ["email"] = "superadmin@ewan.test", ["password"] = SimulationSeeder.DemoPassword });
        return body["data"]!["token"]!.GetValue<string>();
    }

    private static JsonObject Coupon(string code, params (string Key, JsonNode? Value)[] extra)
    {
        var json = new JsonObject
        {
            ["code"] = code,
            ["start_at"] = "2030-01-01 10:00",
            ["end_at"] = "2030-12-31 22:30",
            ["discount_type"] = "percentage",
            ["discount_amount"] = 10,
            ["max_discount"] = 50.7,
            ["max_used_num"] = 100,
            ["max_used_for_user"] = 2,
            ["is_active"] = 1,
        };
        foreach (var (key, value) in extra)
        {
            if (value is null)
            {
                json.Remove(key);
            }
            else
            {
                json[key] = value;
            }
        }

        return json;
    }

    private async Task<JsonNode> OkAsync(HttpMethod method, string path, JsonNode? json, string? token, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var (status, body) = await api.SendAsync(method, path, json, token);
        status.Should().Be(expected, body.ToJsonString());
        return body;
    }

    private async Task<HttpStatusCode> StatusAsync(HttpMethod method, string path, JsonNode? json, string? token = null) =>
        (await api.SendAsync(method, path, json, token)).Status;

    private string Public(string path) => Path.Combine(api.StorageRoot, "public", path);

    [Fact]
    public async Task Admins_create_show_update_list_and_delete_coupons()
    {
        var n = Interlocked.Increment(ref _sequence);
        var admin = await AdminAsync();
        var code = $"CPN{n}";

        (await StatusAsync(HttpMethod.Post, D, new JsonObject(), admin)).Should().Be(HttpStatusCode.UnprocessableEntity);
        var (past, pastBody) = await api.PostAsync(D, Coupon(code, ("start_at", "2020-01-01")), admin);
        (past, pastBody["errors"]!["start_at"]![0]!.GetValue<string>()).Should().Match<(HttpStatusCode, string)>(x => x.Item1 == HttpStatusCode.UnprocessableEntity && x.Item2.Contains(" 20", StringComparison.Ordinal));
        foreach (var bad in new[]
        {
            Coupon(code, ("max_used_num", 3), ("max_used_for_user", 5)),
            Coupon(code, ("max_used_num", null)),
            Coupon(code, ("start_at", "soon"), ("end_at", "later")),
            Coupon(code, ("end_at", "2029-01-01")),
            Coupon(code, ("discount_type", "fixed"), ("is_active", 3), ("addtion_options", "gift"), ("apply_ids", "x")),
        })
        {
            (await StatusAsync(HttpMethod.Post, D, bad, admin)).Should().Be(HttpStatusCode.UnprocessableEntity, bad.ToJsonString());
        }

        var created = (await OkAsync(HttpMethod.Post, D, Coupon(code, ("apply_coupon_on", "special_products"), ("apply_ids", new JsonArray(1)), ("addtion_options", "free_shipping"), ("is_active", null)),
            admin, HttpStatusCode.Created))["data"]!;
        (created["is_active"]!.GetValue<bool>(), created["addtion_options"]!.GetValue<string>()).Should().Be((false, "free_shipping"), "Laravel prints the in-memory model without is_active");
        var id = created["id"]!.GetValue<long>();
        (created["start_at"]!.GetValue<string>(), created["start_time"]!.GetValue<string>(), created["end_time"]!.GetValue<string>(), created["max_discount"]!.GetValue<long>(),
                created["apply_coupon_on"]!.GetValue<string>(), created["image"]!.GetValue<string>().EndsWith("banner-2.jpg", StringComparison.Ordinal))
            .Should().Be(("2030-01-01", "10:00", "22:30", 50L, "all", true), "Riyadh wall-clock; (int) 50.7; targeting is forced to all");
        (await OkAsync(HttpMethod.Get, $"{D}/{created["id"]}", null, admin))["data"]!["is_active"]!.GetValue<bool>().Should().BeTrue("the row keeps the default");
        (await StatusAsync(HttpMethod.Post, D, Coupon(code), admin)).Should().Be(HttpStatusCode.UnprocessableEntity, "code is unique");

        var bare = (await OkAsync(HttpMethod.Post, D, new JsonObject
        {
            ["code"] = code + "B",
            ["start_at"] = "2030-02-01",
            ["end_at"] = "2030-03-01",
            ["discount_type"] = "value",
            ["discount_amount"] = 0,
            ["is_active"] = null,
            ["num_of_used"] = null,
            ["max_discount"] = null,
            ["addtion_options"] = null,
        }, admin, HttpStatusCode.Created))["data"]!;
        (bare["is_active"]!.GetValue<bool>(), bare["max_used_num"]!.GetValue<long>(), bare["max_discount"]!.GetValue<long>()).Should().Be((true, 0L, 0L), "decision 5: null keeps the defaults");
        var bareId = bare["id"]!.GetValue<long>();

        (await OkAsync(HttpMethod.Get, $"{D}/{id}", null, admin))["data"]!["code"]!.GetValue<string>().Should().Be(code);
        (await StatusAsync(HttpMethod.Get, $"{D}/999999", null, admin)).Should().Be(HttpStatusCode.NotFound);
        (await StatusAsync(HttpMethod.Get, $"{D}/abc", null, admin)).Should().Be(HttpStatusCode.NotFound);

        var updated = (await OkAsync(HttpMethod.Put, $"{D}/{id}", new JsonObject { ["discount_amount"] = 15, ["start_at"] = "2020-01-01 08:00", ["code"] = code, ["end_at"] = "2031-01-01" }, admin))["data"]!;
        (updated["discount_amount"]!.GetValue<double>(), updated["start_at"]!.GetValue<string>(), updated["end_at"]!.GetValue<string>()).Should().Be((15d, "2020-01-01", "2031-01-01"));
        (await StatusAsync(HttpMethod.Put, $"{D}/{id}", new JsonObject { ["code"] = code + "B" }, admin)).Should().Be(HttpStatusCode.UnprocessableEntity, "another coupon's code");
        (await OkAsync(HttpMethod.Put, $"{D}/{id}", new JsonObject { ["is_active"] = "0" }, admin))["data"]!["is_active"]!.GetValue<bool>().Should().BeFalse();
        var (failed, failure) = await api.SendAsync(HttpMethod.Put, $"{D}/{id}", new JsonObject { ["start_at"] = null }, admin);
        (failed, failure["status"]!.GetValue<string>()).Should().Be((HttpStatusCode.UnprocessableEntity, "fail"), "Laravel's NOT NULL column, caught");
        (await StatusAsync(HttpMethod.Put, $"{D}/999999", new JsonObject { ["discount_amount"] = 1 }, admin)).Should().Be(HttpStatusCode.NotFound);
        (await StatusAsync(HttpMethod.Put, $"{D}/999999", new JsonObject { ["discount_amount"] = "x" }, admin)).Should().Be(HttpStatusCode.UnprocessableEntity, "validation runs first");

        var (uploaded, withImage) = await api.PostFormAsync($"{D}/{id}", [("_method", "PUT"), ("max_used_num", "7.5")], "image", admin);
        uploaded.Should().Be(HttpStatusCode.OK, withImage.ToJsonString());
        var first = withImage["data"]!["image"]!.GetValue<string>();
        (first.Contains("/images/coupons/", StringComparison.Ordinal), withImage["data"]!["max_used_num"]!.GetValue<long>()).Should().Be((true, 8L));
        var (_, again) = await api.PostFormAsync($"{D}/{id}", [("_method", "PUT")], "image", admin);
        var second = again["data"]!["image"]!.GetValue<string>();
        File.Exists(Public("images/coupons/" + first.Split('/')[^1])).Should().BeFalse("the replaced image is deleted");

        List<long> Ids(JsonNode body) => [.. body["data"]!.AsArray().Select(c => c!["id"]!.GetValue<long>())];
        var listed = await OkAsync(HttpMethod.Get, $"{D}?code={code}", null, admin);
        (Ids(listed), listed["data"]![0]!["discount_amount"]).Should().Match<(List<long>, JsonNode?)>(x => x.Item1.SequenceEqual(new[] { bareId, id }) && x.Item2 == null, "newest first; 0 prints null");
        Ids(await OkAsync(HttpMethod.Get, $"{D}?code={code}&start_at=2020-01-01", null, admin)).Should().Equal(id);
        Ids(await OkAsync(HttpMethod.Get, $"{D}?code={code}&end_at=2030-03-01", null, admin)).Should().Equal(bareId);
        Ids(await OkAsync(HttpMethod.Get, $"{D}?code={code}&end_at=someday", null, admin)).Should().BeEmpty();
        var simple = (await OkAsync(HttpMethod.Get, $"{D}?code={code}&start_at=2020-01-01", null, admin))["data"]![0]!;
        (simple["max_discount"]!.GetValue<long>(), simple["max_used_num"]!.GetValue<long>(), simple["applly_coupon_on"]).Should().Be((50L, 8L, (JsonNode?)null));

        long undated;
        await using (var db = api.CreateContext())
        {
            var coupon = new Coupon { Code = code + "U", DiscountType = "value", DiscountAmount = 1 };
            db.Coupons.Add(coupon);
            await db.SaveChangesAsync(Ct);
            undated = coupon.Id;
        }

        var shown = (await OkAsync(HttpMethod.Get, $"{D}/{undated}", null, admin))["data"]!;
        (shown["start_at"], shown["end_time"]).Should().Be(((JsonNode?)null, (JsonNode?)null), "a coupon without dates (seeded) prints nulls");
        (await StatusAsync(HttpMethod.Post, "/api/client/check_coupon", new JsonObject { ["code"] = code + "U" })).Should().Be(HttpStatusCode.UnprocessableEntity);

        await using (var db = api.CreateContext())
        {
            var user = await db.Users.OrderBy(u => u.Id).Select(u => u.Id).FirstAsync(Ct);
            var checkout = new Checkout { UserId = user, Code = "CK" + n };
            db.Checkouts.Add(checkout);
            await db.SaveChangesAsync(Ct);
            db.CouponRedemptions.Add(new CouponRedemption { CouponId = bareId, CheckoutId = checkout.Id, UserId = user, Discount = 1 });
            db.CouponTargets.Add(new CouponTarget { CouponId = id, TargetType = "category", TargetId = 1 });
            db.CouponUsers.Add(new CouponUser { CouponId = id, UserId = user });
            db.CouponSegments.Add(new CouponSegment { CouponId = id, Segment = "new" });
            await db.SaveChangesAsync(Ct);
        }

        (await StatusAsync(HttpMethod.Delete, $"{D}/{bareId}", null, admin)).Should().Be(HttpStatusCode.UnprocessableEntity, "decision 6: a redeemed coupon stays");
        (await OkAsync(HttpMethod.Delete, $"{D}/{id}", null, admin))["messages"]!.GetValue<string>().Should().NotBeEmpty();
        File.Exists(Public("images/coupons/" + second.Split('/')[^1])).Should().BeFalse();
        (await StatusAsync(HttpMethod.Delete, $"{D}/{id}", null, admin)).Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Clients_list_usable_coupons_and_check_one_against_their_cart()
    {
        var n = Interlocked.Increment(ref _sequence);
        var now = DateTime.UtcNow;
        Coupon Make(string suffix, Action<Coupon>? change = null)
        {
            var coupon = new Coupon
            {
                Code = $"CK{n}{suffix}",
                DiscountType = "value",
                DiscountAmount = 5,
                MaxUsedNum = 10,
                NumOfUsed = 0,
                StartAt = now.AddDays(-1),
                EndAt = now.AddDays(1),
            };
            change?.Invoke(coupon);
            return coupon;
        }

        var (ok, inactive, exhausted, unlimited, future, perUser, percent, free) = (Make("ok"), Make("off", c => c.IsActive = false), Make("used", c => c.NumOfUsed = 10),
            Make("null", c => c.MaxUsedNum = null), Make("later", c => c.StartAt = now.AddDays(2)), Make("user", c => c.MaxUsedForUser = 1),
            Make("pct", c => (c.DiscountType, c.DiscountAmount, c.ImageFile) = ("percentage", 0, "c.png")), Make("free", c => c.AdditionOptions = "free_shipping"));
        long buyer, variant;
        await using (var db = api.CreateContext())
        {
            db.Coupons.AddRange(ok, inactive, exhausted, unlimited, future, perUser, percent, free);
            var saudi = await db.Countries.FirstAsync(c => c.PhoneCode == "966", Ct);
            var phone = "518" + n.ToString("D6", CultureInfo.InvariantCulture);
            var user = new User
            {
                AccountType = AccountTypes.Provider,
                FullName = "Coupon " + phone,
                Email = "cp" + phone + "@ewan.test",
                PhoneCode = "966",
                Phone = phone,
                Password = LaravelPasswordHasher.Hash("Secret12!"),
                IsActive = true,
                PhoneVerifiedAt = DateTime.UtcNow,
                CountryId = saudi.Id,
                Provider = new Provider { StoreName = "Coupon " + phone, PhoneCode = "966", Phone = phone, RegisterCompleteStep = 2 },
            };
            db.Users.Add(user);
            await db.SaveChangesAsync(Ct);
            buyer = user.Id;
            variant = await db.ProviderListingVariants.Where(v => v.Quantity > 5 && !v.IsOffer).OrderBy(v => v.Id).Select(v => v.Id).FirstAsync(Ct);
            var checkout = new Checkout { UserId = buyer, Code = "CU" + n };
            db.Checkouts.Add(checkout);
            await db.SaveChangesAsync(Ct);
            db.CouponRedemptions.Add(new CouponRedemption { CouponId = perUser.Id, CheckoutId = checkout.Id, UserId = buyer, Discount = 1 });
            await db.SaveChangesAsync(Ct);
        }

        var codes = new List<string>();
        for (var page = 1; ; page++)
        {
            var body = await OkAsync(HttpMethod.Get, "/api/client/coupons?page=" + page, null, null);
            var items = body["data"]!.AsArray();
            codes.AddRange(items.Select(c => c!["code"]!.GetValue<string>()));
            if (items.Count < 6)
            {
                break;
            }
        }

        codes.Where(c => c.StartsWith($"CK{n}", StringComparison.Ordinal)).Should().BeEquivalentTo([ok.Code, perUser.Code, percent.Code, free.Code], "decision 4: uses left");

        async Task<string> Refused(string code, string? token = null)
        {
            var (status, body) = await api.PostAsync("/api/client/check_coupon", new JsonObject { ["code"] = code, ["guest_token"] = "none" + n }, token);
            status.Should().Be(HttpStatusCode.UnprocessableEntity, body.ToJsonString());
            return body["errors"]?.ToJsonString() ?? body["message"]!.GetValue<string>();
        }

        (await Refused(inactive.Code)).Should().Be("The coupon is not active");
        (await Refused(exhausted.Code)).Should().NotBeEmpty();
        (await Refused(unlimited.Code)).Should().Be(await Refused(exhausted.Code), "a null max counts as used up");
        (await Refused(future.Code)).Should().NotBe(await Refused(inactive.Code));
        (await Refused("nope" + n)).Should().Contain("code");
        (await StatusAsync(HttpMethod.Post, "/api/client/check_coupon", new JsonObject { ["code"] = new JsonArray("x") })).Should().Be(HttpStatusCode.UnprocessableEntity);
        (await StatusAsync(HttpMethod.Post, "/api/client/check_coupon", new JsonObject { ["code"] = ok.Code, ["address_id"] = 999999 })).Should().Be(HttpStatusCode.UnprocessableEntity);

        var (_, login) = await api.PostAsync("/api/provider/login", new JsonObject
        {
            ["phone"] = "518" + n.ToString("D6", CultureInfo.InvariantCulture),
            ["password"] = "Secret12!",
            ["country_id"] = 1,
            ["device_token"] = "cp-" + n,
            ["type"] = "android",
        });
        var token = (login["data"]?["token"] ?? login["token"])!.GetValue<string>();
        (await Refused(perUser.Code, token)).Should().NotBe(await Refused(exhausted.Code), "used once by this user");
        (await OkAsync(HttpMethod.Post, "/api/client/check_coupon", new JsonObject { ["code"] = perUser.Code, ["guest_token"] = "g" + n }, null))["data"].Should().BeNull("a guest has no uses; no cart");

        var guest = "g" + n;
        await OkAsync(HttpMethod.Post, "/api/client/carts", new JsonObject { ["provider_product_detail_id"] = variant, ["quantity"] = 2, ["guest_token"] = guest }, null);
        var priced = await OkAsync(HttpMethod.Post, "/api/client/check_coupon", new JsonObject { ["code"] = ok.Code, ["guest_token"] = guest }, null);
        (priced["coupon_price"]!.GetValue<double>(), priced["shipping_price"]!.GetValue<double>()).Should().Be((5d, 0d));

        await using (var db = api.CreateContext())
        {
            db.Addresses.Add(new Address { UserId = buyer, IsDefault = true, Lat = 24.8m, Lng = 46.7m, FullName = "Buyer", Name = "Home", PhoneCode = "966", Phone = "0500000000" });
            await db.SaveChangesAsync(Ct);
        }

        await api.SettingAsync("shipping_on", "distance");
        try
        {
            await OkAsync(HttpMethod.Post, "/api/client/carts", new JsonObject { ["provider_product_detail_id"] = variant, ["quantity"] = 1 }, token);
            var cart = await OkAsync(HttpMethod.Get, "/api/client/carts", null, token);
            var plain = await OkAsync(HttpMethod.Post, "/api/client/check_coupon", new JsonObject { ["code"] = ok.Code }, token);
            plain["shipping_price"]!.GetValue<double>().Should().BeApproximately(cart["shipping_price"]!.GetValue<double>() / 0.75, 0.02, "check_coupon prints the plain shipping");
            (await OkAsync(HttpMethod.Post, "/api/client/check_coupon", new JsonObject { ["code"] = free.Code }, token))["shipping_price"]!.GetValue<double>().Should().Be(0);
        }
        finally
        {
            await api.SettingAsync("shipping_on", "city");
        }

        var client = (await OkAsync(HttpMethod.Get, "/api/client/coupons?page=1", null, null))["data"]!.AsArray().Select(c => c!)
            .Concat((await OkAsync(HttpMethod.Get, "/api/client/coupons?page=2", null, null))["data"]!.AsArray().Select(c => c!))
            .First(c => c["code"]!.GetValue<string>() == percent.Code);
        (client["discount_amount"], client["applly_coupon_on"]!.GetValue<string>(), client["image"]!.GetValue<string>().EndsWith("/images/coupons/c.png", StringComparison.Ordinal))
            .Should().Be(((JsonNode?)null, "", true));
    }
}
