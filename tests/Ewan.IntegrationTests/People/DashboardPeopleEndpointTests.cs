using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Ewan.Domain.Model;
using Ewan.Infrastructure.Seeding;
using Ewan.IntegrationTests.Auth;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.People;

/// <summary>
/// S-033 behaviour the seed-agnostic goldens cannot reach: kept avatars and location fields (decisions 2–3), filters,
/// soft deletes, the provider store filters and parent-category links.
/// </summary>
[Trait("Category", "S033")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class DashboardPeopleEndpointTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private static int _sequence = 300;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static int Next() => Interlocked.Increment(ref _sequence);

    private async Task<string> SuperAdminAsync()
    {
        var (_, body) = await api.PostAsync("/api/dashboard/login", new JsonObject { ["email"] = "superadmin@ewan.test", ["password"] = SimulationSeeder.DemoPassword });
        return body["data"]!["token"]!.GetValue<string>();
    }

    private static List<(string, string)> ClientForm(int n) =>
    [
        ("full_name", "People Client " + n), ("password", "People#2026x"), ("email", $"people{n}@ewan.test"), ("phone_code", "966"),
        ("phone", "٠5" + (60000000 + n).ToString(CultureInfo.InvariantCulture)), ("country_id", "1"), ("lat", "24.123456"), ("lng", "46.5"),
        ("location_description", "Olaya street"), ("is_active", "1"),
    ];

    [Fact]
    public async Task Client_store_keeps_the_avatar_and_update_keeps_unsent_location_fields()
    {
        var token = await SuperAdminAsync();
        var n = Next();
        var (status, body) = await api.PostFormAsync("/api/dashboard/client", ClientForm(n), "avatar", token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body["data"]!["avatar"]!.GetValue<string>().Should().Contain("/images/user/", "decision 3: the uploaded avatar is kept");
        body["data"]!["phone"]!.GetValue<string>().Should().Be((560000000 + n).ToString(CultureInfo.InvariantCulture), "Arabic digits and the leading 0 are normalised");
        body["data"]!["lat"]!.GetValue<double>().Should().Be(24.1235);
        var id = body["data"]!["id"]!.GetValue<long>();
        await using (var db = api.CreateContext())
        {
            (await db.Wallets.CountAsync(w => w.UserId == id, Ct)).Should().Be(1);
        }

        var (updated, updatedBody) = await api.SendAsync(HttpMethod.Put, $"/api/dashboard/client/{id}", new JsonObject { ["full_name"] = "People Renamed", ["is_active"] = "0" }, token);
        updated.Should().Be(HttpStatusCode.OK);
        var data = updatedBody["data"]!;
        (data["full_name"]!.GetValue<string>(), data["is_active"]!.GetValue<bool>(), data["country"]!["id"]!.GetValue<long>(), data["location_description"]!.GetValue<string>())
            .Should().Be(("People Renamed", false, 1L, "Olaya street"), "decision 2: unsent location fields are kept");
        updatedBody["message"]!.GetValue<string>().Should().Be("update successfully");

        string oldAvatar;
        await using (var db = api.CreateContext())
        {
            oldAvatar = (await db.Users.SingleAsync(u => u.Id == id, Ct)).AvatarFile!;
        }

        var oldFile = Path.Combine(api.StorageRoot, "public", "images", "user", oldAvatar);
        File.Exists(oldFile).Should().BeTrue();
        var (replaced, _) = await api.PostFormAsync($"/api/dashboard/client/{id}", [("_method", "PUT"), ("lat", ""), ("location_description", "")], "avatar", token);
        replaced.Should().Be(HttpStatusCode.OK);
        File.Exists(oldFile).Should().BeFalse("the replaced avatar is deleted");
        var (_, cleared) = await api.SendAsync(HttpMethod.Get, $"/api/dashboard/client/{id}", token: token);
        (cleared["data"]!["lat"], cleared["data"]!["location_description"]).Should().Be((null, null), "a sent empty value clears");

        var (taken, takenBody) = await api.PostFormAsync("/api/dashboard/client", ClientForm(n), "avatar", token);
        taken.Should().Be(HttpStatusCode.UnprocessableEntity);
        takenBody["errors"]!.AsObject().Select(e => e.Key).Should().Equal("email", "phone");
        var renamedEmail = new JsonObject { ["email"] = $"people{n}@ewan.test", ["phone"] = (560000000 + n).ToString(CultureInfo.InvariantCulture), ["phone_code"] = "966" };
        (await api.SendAsync(HttpMethod.Put, $"/api/dashboard/client/{id}", renamedEmail, token)).Status.Should().Be(HttpStatusCode.OK, "its own email and phone are ignored");

        var (weak, weakBody) = await api.PostAsync("/api/dashboard/client", new JsonObject { ["password"] = "weakpassword" }, token, "ar");
        weak.Should().Be(HttpStatusCode.UnprocessableEntity);
        weakBody["errors"]!["password"]![0]!.GetValue<string>().Should().Contain("8 أحرف");
    }

    [Fact]
    public async Task Lists_filter_by_keyword_country_dates_and_status_and_deletes_are_soft()
    {
        var token = await SuperAdminAsync();
        var n = Next();
        var (_, created) = await api.PostFormAsync("/api/dashboard/client", ClientForm(n), "avatar", token);
        var id = created["data"]!["id"]!.GetValue<long>();
        var email = $"people{n}@ewan.test";

        async Task<long> TotalAsync(string query) =>
            (await api.SendAsync(HttpMethod.Get, "/api/dashboard/client?" + query, token: token)).Body["meta"]!["total"]!.GetValue<long>();

        var today = DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var tomorrow = DateTime.UtcNow.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        (await TotalAsync($"keyword={email}&country_id=1&status=active&start_date={today}&end_date={tomorrow}")).Should().Be(1);
        (await TotalAsync($"keyword={email}&country_id=2")).Should().Be(0);
        (await TotalAsync($"keyword={email}&start_date=2000-01-01&end_date=2000-01-02")).Should().Be(0);
        (await TotalAsync($"keyword={email}&start_date=soon&end_date=later")).Should().Be(0, "an unreadable bound matches nothing");
        (await TotalAsync($"keyword={email}&start_date={today}&end_date=later")).Should().Be(0, "an unreadable end bound matches nothing");
        (await TotalAsync($"keyword={email}&start_date={today}")).Should().Be(1, "one bound alone is ignored");
        (await TotalAsync($"keyword={email}&status=not_active")).Should().Be(0);
        (await TotalAsync($"keyword={email}&status=other")).Should().Be(1);

        var all = (await api.SendAsync(HttpMethod.Get, "/api/dashboard/clients_without_pagination", token: token)).Body["data"]!.AsArray();
        all[0]!["id"]!.GetValue<long>().Should().Be(id, "newest first");
        all.Should().OnlyContain(c => c!["user_type"]!.GetValue<string>() == "client");

        (await api.SendAsync(HttpMethod.Delete, $"/api/dashboard/client/{id}", token: token)).Body["messages"]!.GetValue<string>().Should().Be("deleted successfully");
        await using (var db = api.CreateContext())
        {
            (await db.Users.IgnoreQueryFilters().SingleAsync(u => u.Id == id, Ct)).DeletedAt.Should().NotBeNull("SoftDeletes");
        }

        (await TotalAsync($"keyword={email}")).Should().Be(0);
        (await api.SendAsync(HttpMethod.Put, $"/api/dashboard/client/{id}", new JsonObject(), token)).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    [Trait("Category", "G09")]
    public async Task Provider_lists_filter_by_store_and_parent_category_links_can_be_removed()
    {
        var token = await SuperAdminAsync();
        long provider, cityId, countryId, root, child;
        await using (var db = api.CreateContext())
        {
            var store = await db.Providers.Where(p => p.CityId != null && p.CountryId != null).OrderBy(p => p.Id).FirstAsync(Ct);
            (provider, cityId, countryId) = (store.UserId, store.CityId!.Value, store.CountryId!.Value);
            root = await db.Categories.Where(c => c.ParentId == null).Select(c => c.Id).FirstAsync(Ct);
            child = await db.Categories.Where(c => c.ParentId != null).Select(c => c.Id).FirstAsync(Ct);
            db.ProviderCategories.RemoveRange(db.ProviderCategories.Where(pc => pc.ProviderUserId == provider && (pc.CategoryId == root || pc.CategoryId == child)));
            await db.SaveChangesAsync(Ct);
            db.ProviderCategories.AddRange(new ProviderCategory { ProviderUserId = provider, CategoryId = root }, new ProviderCategory { ProviderUserId = provider, CategoryId = child });
            await db.SaveChangesAsync(Ct);
        }

        var phone = await ProviderPhoneAsync(provider);
        async Task<long> TotalAsync(string query) =>
            (await api.SendAsync(HttpMethod.Get, "/api/dashboard/provider?" + query, token: token)).Body["meta"]!["total"]!.GetValue<long>();
        (await TotalAsync($"keyword={phone}&country_id={countryId}&city_id={cityId}")).Should().Be(1);
        (await TotalAsync($"keyword={phone}&city_id=999999")).Should().Be(0);
        (await TotalAsync($"keyword={phone}&country_id=999999")).Should().Be(0);
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/providers_without_pagination", token: token)).Body["data"]!.AsArray()
            .Should().OnlyContain(p => p!["user_type"]!.GetValue<string>() == "provider");

        JsonObject Link(long category) => new() { ["user_id"] = provider, ["category_id"] = category };
        (await api.PostAsync("/api/dashboard/delete_provider_category", Link(child), token)).Status.Should().Be(HttpStatusCode.UnprocessableEntity, "only parent links");
        (await api.PostAsync("/api/dashboard/delete_provider_category", Link(root), token)).Status.Should().Be(HttpStatusCode.OK);
        (await api.PostAsync("/api/dashboard/delete_provider_category", Link(root), token)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        // G-09 decision 1: an unknown account is refused like a missing link (Laravel answered 500).
        var (missingStatus, missing) = await api.PostAsync("/api/dashboard/delete_provider_category", new JsonObject { ["user_id"] = 999999, ["category_id"] = root }, token);
        (missingStatus, missing["status"]!.GetValue<string>(), missing["data"]).Should().Be((HttpStatusCode.UnprocessableEntity, "fail", (JsonNode?)null));
        await using (var db = api.CreateContext())
        {
            (await db.ProviderCategories.AnyAsync(pc => pc.ProviderUserId == provider && pc.CategoryId == child, Ct)).Should().BeTrue();
        }

        (await api.SendAsync(HttpMethod.Delete, $"/api/dashboard/provider/{provider}", token: token)).Status.Should().Be(HttpStatusCode.OK);
        (await TotalAsync($"keyword={phone}")).Should().Be(0);
        (await api.SendAsync(HttpMethod.Delete, $"/api/dashboard/client/{provider}", token: token)).Status.Should().Be(HttpStatusCode.NotFound, "a provider is not a client");
    }

    [Fact]
    public async Task An_update_the_rules_pass_but_the_live_phone_index_refuses_answers_laravels_caught_422()
    {
        var token = await SuperAdminAsync();
        JsonObject Json(int n) => new()
        {
            ["full_name"] = "Json Client " + n,
            ["password"] = "Json#2026xy",
            ["email"] = $"json{n}@ewan.test",
            ["phone_code"] = "966",
            ["phone"] = (570000000 + n).ToString(CultureInfo.InvariantCulture),
            ["country_id"] = 1,
            ["is_active"] = 1,
        };
        var (a, b) = (Next(), Next());
        var (_, first) = await api.PostAsync("/api/dashboard/client", Json(a), token);
        (await api.PostAsync("/api/dashboard/client", Json(b), token)).Status.Should().Be(HttpStatusCode.OK);
        var id = first["data"]!["id"]!.GetValue<long>();
        first["data"]!["avatar"]!.GetValue<string>().Should().EndWith("/dashboardAssets/images/backgrounds/avatar.jpg");

        // No phone_code: the rule looks for the phone under '' (free) while the account keeps 966, which the live index refuses.
        var (refused, body) = await api.SendAsync(HttpMethod.Put, $"/api/dashboard/client/{id}",
            new JsonObject { ["phone"] = (570000000 + b).ToString(CultureInfo.InvariantCulture) }, token);
        (refused, body["status"]!.GetValue<string>(), body["messages"]).Should().Match<(HttpStatusCode, string, JsonNode?)>(r =>
            r.Item1 == HttpStatusCode.UnprocessableEntity && r.Item2 == "fail" && r.Item3 != null);

        var (cleared, clearedBody) = await api.SendAsync(HttpMethod.Put, $"/api/dashboard/client/{id}",
            new JsonObject { ["email"] = null, ["phone_code"] = null, ["country_id"] = "" }, token);
        cleared.Should().Be(HttpStatusCode.OK);
        (clearedBody["data"]!["email"], clearedBody["data"]!["phone_code"], clearedBody["data"]!["country"]).Should().Be((null, null, null),
            "sent nulls clear the email, the phone code and the country");
    }

    private async Task<string> ProviderPhoneAsync(long id)
    {
        await using var db = api.CreateContext();
        return await db.Users.Where(u => u.Id == id).Select(u => u.Phone).SingleAsync(Ct);
    }
}
