using System.Net;
using System.Text.Json.Nodes;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Countries;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Coupons;

/// <summary>F-08: coupons for chosen users or segments — who sees them, who may redeem them, who is told.</summary>
[Trait("Category", "F08")]
[Collection(Infrastructure.SeededDatabaseGroup.Name)]
public sealed class TargetedCouponTests(CountriesApiFixture api) : IClassFixture<CountriesApiFixture>
{
    private const string D = "/api/dashboard/coupon";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_coupon_for_chosen_users_is_shown_to_and_redeemed_by_them_only_and_each_is_told_once()
    {
        var admin = await api.TokenForAsync(u => u.Email == "superadmin@ewan.test");
        var (chosen, chosenToken) = await UserAsync(AccountTypes.Client);
        var (later, _) = await UserAsync(AccountTypes.Client);
        var (other, otherToken) = await UserAsync(AccountTypes.Client);
        var staff = await StaffIdAsync();
        var code = "F08U" + chosen;

        // Validation: a list is needed for "users", of non-staff accounts; the audience must be known.
        (await SaveAsync(null, Body(code, ("audience", "users")), admin)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await SaveAsync(null, Body(code, ("audience", "users"), ("user_ids", new JsonArray(staff))), admin)).Status.Should().Be(HttpStatusCode.UnprocessableEntity, "staff cannot be targeted");
        (await SaveAsync(null, Body(code, ("audience", "friends")), admin)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);

        var created = await SaveAsync(null, Body(code, ("audience", "users"), ("user_ids", new JsonArray(chosen, chosen))), admin);
        created.Status.Should().Be(HttpStatusCode.Created, created.Body.ToJsonString());
        var id = created.Body["data"]!["id"]!.GetValue<long>();
        Audience(created.Body["data"]!).Should().Be("users|" + chosen + "|");
        (await NoticesAsync(chosen, id)).Should().Be(1, "decision 5: told when targeted");

        // Usable from now on; saving again tells nobody twice; a user added later is told.
        (await SaveAsync(id, new JsonObject { ["start_at"] = "2020-01-01 08:00" }, admin)).Status.Should().Be(HttpStatusCode.OK);
        var updated = await SaveAsync(id, new JsonObject { ["audience"] = "users", ["user_ids"] = new JsonArray(chosen, later) }, admin);
        Audience(updated.Body["data"]!).Should().Be("users|" + chosen + "," + later + "|");
        ((await NoticesAsync(chosen, id)), (await NoticesAsync(later, id)), (await NoticesAsync(other, id))).Should().Be((1, 1, 0));
        Audience((await api.SendJsonAsync(HttpMethod.Get, $"{D}/{id}", admin)).Body["data"]!).Should().Be("users|" + chosen + "," + later + "|");

        // Only the chosen see it and may redeem it; guests and others are refused "not available".
        (await ListedAsync(chosenToken)).Should().Contain(code);
        (await ListedAsync(otherToken)).Should().NotContain(code);
        (await ListedAsync(null)).Should().NotContain(code);
        (await CheckAsync(code, chosenToken)).Status.Should().Be(HttpStatusCode.OK);
        var refused = await CheckAsync(code, otherToken);
        (refused.Status, refused.Body["message"]!.GetValue<string>()).Should().Be((HttpStatusCode.UnprocessableEntity, "This coupon is not available to you"));
        (await CheckAsync(code, null)).Body["message"]!.GetValue<string>().Should().Be("This coupon is not available to you");

        // An ended coupon tells no one; back to everyone, the list is cleared and all may use it.
        (await SaveAsync(id, new JsonObject { ["end_at"] = "2021-01-01", ["audience"] = "users", ["user_ids"] = new JsonArray(chosen, later, other) }, admin)).Status.Should().Be(HttpStatusCode.OK);
        (await NoticesAsync(other, id)).Should().Be(0, "an ended coupon is not announced");
        (await SaveAsync(id, new JsonObject { ["end_at"] = "2031-01-01", ["audience"] = "everyone" }, admin)).Body["data"]!.Apply(Audience).Should().Be("everyone||");
        (await ListedAsync(otherToken)).Should().Contain(code);
        (await NoticesAsync(other, id)).Should().Be(0, "everyone's coupons are not announced");
    }

    [Fact]
    public async Task A_coupon_for_segments_follows_its_members_and_tells_members_of_segments_as_they_are_added()
    {
        var admin = await api.TokenForAsync(u => u.Email == "superadmin@ewan.test");
        var (fresh, freshToken) = await UserAsync(AccountTypes.Client);
        var (provider, providerToken) = await UserAsync(AccountTypes.Provider);
        long returning;
        await using (var db = api.CreateContext())
        {
            returning = await db.Orders.Where(o => o.Status == "finished" || o.Status == "delivered")
                .Join(db.Users.Where(u => u.AccountType == AccountTypes.Client), o => o.UserId, u => u.Id, (o, u) => u.Id).FirstAsync(Ct);
        }

        var returningToken = await api.TokenForAsync(u => u.Id == returning);
        var code = "F08S" + fresh;
        (await SaveAsync(null, Body(code, ("audience", "segments"), ("segments", new JsonArray("vip"))), admin)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await SaveAsync(null, Body(code, ("audience", "segments")), admin)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);

        var created = await SaveAsync(null, Body(code, ("audience", "segments"), ("segments", new JsonArray("providers"))), admin);
        var id = created.Body["data"]!["id"]!.GetValue<long>();
        ((await NoticesAsync(provider, id)), (await NoticesAsync(fresh, id))).Should().Be((1, 0));

        // Adding a segment tells its members only.
        var updated = await SaveAsync(id, new JsonObject { ["start_at"] = "2020-01-01 08:00", ["audience"] = "segments", ["segments"] = new JsonArray("new_customers", "providers") }, admin);
        Audience(updated.Body["data"]!).Should().Be("segments||new_customers,providers");
        ((await NoticesAsync(provider, id)), (await NoticesAsync(fresh, id)), (await NoticesAsync(returning, id))).Should().Be((1, 1, 0));

        // A paused coupon tells no one; switched on again, all its segments are told.
        (await SaveAsync(id, new JsonObject { ["is_active"] = "0", ["audience"] = "segments", ["segments"] = new JsonArray("providers", "new_customers") }, admin)).Status.Should().Be(HttpStatusCode.OK);
        (await SaveAsync(id, new JsonObject { ["is_active"] = "1" }, admin)).Status.Should().Be(HttpStatusCode.OK);
        ((await NoticesAsync(provider, id)), (await NoticesAsync(fresh, id))).Should().Be((2, 2));

        // Members see it; a client with a completed order is not a new customer.
        (await ListedAsync(freshToken)).Should().Contain(code);
        (await ListedAsync(providerToken)).Should().Contain(code);
        (await ListedAsync(returningToken)).Should().NotContain(code);
        (await CheckAsync(code, returningToken)).Body["message"]!.GetValue<string>().Should().Be("This coupon is not available to you");
        (await CheckAsync(code, freshToken)).Status.Should().Be(HttpStatusCode.OK);

        await using (var db = api.CreateContext())
        {
            var notice = await db.Notifications.Where(n => n.UserId == fresh && n.Data.Contains("\"notify_type\":\"coupon\"")).OrderBy(n => n.Id).FirstAsync(Ct);
            var data = JsonNode.Parse(notice.Data)!;
            (notice.Type, data["body"]!["en"]!.GetValue<string>(), data["body"]!["ar"]!.GetValue<string>(), data["title"]!["en"]!.GetValue<string>())
                .Should().Be((@"App\Notifications\CouponTargetNotification", $"Use the code {code} for a discount on your next order", $"استخدم الكود {code} للحصول على خصم على طلبك القادم", "A coupon for you"));
        }
    }

    private static JsonObject Body(string code, params (string Key, JsonNode Value)[] extra)
    {
        var json = new JsonObject
        {
            ["code"] = code,
            ["start_at"] = "2030-01-01 10:00",
            ["end_at"] = "2031-12-31 22:30",
            ["discount_type"] = "value",
            ["discount_amount"] = 5,
            ["max_used_num"] = 100,
            ["is_active"] = 1,
        };
        foreach (var (key, value) in extra)
        {
            json[key] = value;
        }

        return json;
    }

    private static string Audience(JsonNode coupon) =>
        coupon["audience"]!.GetValue<string>() + "|" + string.Join(',', coupon["user_ids"]!.AsArray().Select(u => u!.GetValue<long>()))
        + "|" + string.Join(',', coupon["segments"]!.AsArray().Select(s => s!.GetValue<string>()));

    private Task<(HttpStatusCode Status, JsonNode Body)> SaveAsync(long? id, JsonObject body, string admin) =>
        id is null ? api.SendJsonAsync(HttpMethod.Post, D, admin, body) : api.SendJsonAsync(HttpMethod.Put, $"{D}/{id}", admin, body);

    private Task<(HttpStatusCode Status, JsonNode Body)> CheckAsync(string code, string? token) =>
        api.SendJsonAsync(HttpMethod.Post, "/api/client/check_coupon", token, new JsonObject { ["code"] = code, ["guest_token"] = "f08-" + code });

    private async Task<List<string>> ListedAsync(string? token)
    {
        var codes = new List<string>();
        for (var page = 1; ; page++)
        {
            var items = (await api.SendJsonAsync(HttpMethod.Get, "/api/client/coupons?page=" + page, token)).Body["data"]!.AsArray();
            codes.AddRange(items.Select(c => c!["code"]!.GetValue<string>()));
            if (items.Count < 6)
            {
                return codes;
            }
        }
    }

    private async Task<int> NoticesAsync(long userId, long couponId)
    {
        await using var db = api.CreateContext();
        var id = "\"notify_id\":" + couponId + "}";
        return await db.Notifications.CountAsync(n => n.UserId == userId && n.Data.Contains("\"notify_type\":\"coupon\"") && n.Data.Contains(id), Ct);
    }

    private async Task<long> StaffIdAsync()
    {
        await using var db = api.CreateContext();
        return await db.Users.Where(u => u.AccountType == AccountTypes.Staff).Select(u => u.Id).FirstAsync(Ct);
    }

    private async Task<(long Id, string Token)> UserAsync(string type)
    {
        await using var db = api.CreateContext();
        var phone = "57" + Random.Shared.Next(10_000_000, 99_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var user = new User { AccountType = type, FullName = "F08 " + type, PhoneCode = "966", Phone = phone, IsActive = true };
        if (type == AccountTypes.Provider)
        {
            user.Provider = new Provider { StoreName = "F08 store " + phone };
        }

        db.Users.Add(user);
        await db.SaveChangesAsync(Ct);
        return (user.Id, await api.TokenForAsync(u => u.Id == user.Id));
    }
}

internal static class JsonNodeApply
{
    public static T Apply<T>(this JsonNode node, Func<JsonNode, T> f) => f(node);
}
