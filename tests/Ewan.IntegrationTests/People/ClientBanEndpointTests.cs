using System.Net;
using System.Text.Json.Nodes;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Countries;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.People;

/// <summary>
/// G-06 (front-end ticket B9): the dashboard sees a client's ban, bans with a reason and lifts the ban (key
/// <c>client.ban</c>); the client app is refused on its next request while banned.
/// </summary>
[Trait("Category", "G06")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class ClientBanEndpointTests(CountriesApiFixture api) : IClassFixture<CountriesApiFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<long> GoodClientAsync(int skip)
    {
        await using var db = api.CreateContext();
        return await db.Users.Where(u => u.AccountType == AccountTypes.Client && u.IsActive && !u.IsBanned).OrderBy(u => u.Id).Skip(skip).Select(u => u.Id).FirstAsync(Ct);
    }

    [Fact]
    public async Task A_ban_shows_on_the_lists_and_details_refuses_the_app_and_lifts_cleanly()
    {
        var admin = await api.TokenForAsync(u => u.Email == "superadmin@ewan.test");
        var id = await GoodClientAsync(0);
        var app = await api.TokenForAsync(u => u.Id == id);
        (await api.SendJsonAsync(HttpMethod.Get, "/api/client/profile", app)).Status.Should().Be(HttpStatusCode.OK);

        var (status, body) = await api.SendJsonAsync(HttpMethod.Post, $"/api/dashboard/client/{id}/ban", admin, new JsonObject { ["ban_reason"] = "Repeated fake orders" });
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body["message"]!.GetValue<string>().Should().Be("The client was banned");
        (body["data"]!["id"]!.GetValue<long>(), body["data"]!["is_ban"]!.GetValue<bool>(), body["data"]!["ban_reason"]!.GetValue<string>())
            .Should().Be((id, true, "Repeated fake orders"));

        var refused = await api.SendJsonAsync(HttpMethod.Get, "/api/client/profile", app);
        refused.Status.Should().Be(HttpStatusCode.Forbidden, "the ban applies on the next request (Q-02)");
        refused.Body["message"]!.GetValue<string>().Should().Be("The account is banned by admin Repeated fake orders");

        var details = (await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/client/{id}", admin)).Body["data"]!;
        (details["is_ban"]!.GetValue<bool>(), details["ban_reason"]!.GetValue<string>()).Should().Be((true, "Repeated fake orders"));
        var listed = (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/clients_without_pagination", admin)).Body["data"]!.AsArray().Single(c => c!["id"]!.GetValue<long>() == id)!;
        (listed["is_ban"]!.GetValue<bool>(), listed["ban_reason"]!.GetValue<string>()).Should().Be((true, "Repeated fake orders"));
        var page = (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/client", admin)).Body["data"]!.AsArray();
        page.Should().OnlyContain(c => c!.AsObject().ContainsKey("is_ban") && c.AsObject().ContainsKey("ban_reason"));
        page.Select(c => c!.AsObject().Select(p => p.Key).ToList()).First().Should().EndWith(["is_active", "country", "is_ban", "ban_reason"], "the new keys come after the existing ones");

        var again = await api.SendJsonAsync(HttpMethod.Post, $"/api/dashboard/client/{id}/ban", admin, new JsonObject { ["ban_reason"] = "Abusive reviews" });
        (again.Status, again.Body["data"]!["ban_reason"]!.GetValue<string>()).Should().Be((HttpStatusCode.OK, "Abusive reviews"), "banning again replaces the reason");
        (await api.SendJsonAsync(HttpMethod.Get, "/api/client/profile", app, locale: "ar")).Body["message"]!.GetValue<string>()
            .Should().Be("الحساب محظور من الإدارة بسبب: Abusive reviews", "G-08 decision 2: a space before the reason (the front-end saw «بسببAbusive»)");

        (status, body) = await api.SendJsonAsync(HttpMethod.Post, $"/api/dashboard/client/{id}/unban", admin, locale: "ar");
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body["message"]!.GetValue<string>().Should().Be("تم رفع الحظر عن العميل");
        (body["data"]!["is_ban"]!.GetValue<bool>(), body["data"]!["ban_reason"]).Should().Be((false, (JsonNode?)null));
        (await api.SendJsonAsync(HttpMethod.Get, "/api/client/profile", app)).Status.Should().Be(HttpStatusCode.OK, "the same token works again");
        (await api.SendJsonAsync(HttpMethod.Post, $"/api/dashboard/client/{id}/unban", admin)).Status.Should().Be(HttpStatusCode.OK, "lifting a lifted ban changes nothing");

        await using var db = api.CreateContext();
        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == id, Ct);
        (user.IsBanned, user.BanReason, user.IsActive).Should().Be((false, (string?)null, true), "the active flag is not touched");
    }

    [Fact]
    public async Task A_ban_needs_a_reason_a_client_and_the_ban_permission()
    {
        var admin = await api.TokenForAsync(u => u.Email == "superadmin@ewan.test");
        var id = await GoodClientAsync(1);

        var (status, body) = await api.SendJsonAsync(HttpMethod.Post, $"/api/dashboard/client/{id}/ban", admin, new JsonObject());
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("ban_reason");
        (await api.SendJsonAsync(HttpMethod.Post, $"/api/dashboard/client/{id}/ban", admin, new JsonObject { ["ban_reason"] = "no" })).Status
            .Should().Be(HttpStatusCode.UnprocessableEntity, "3 to 250 characters");

        long provider;
        await using (var db = api.CreateContext())
        {
            provider = await db.Users.Where(u => u.AccountType == AccountTypes.Provider && !u.IsBanned).Select(u => u.Id).FirstAsync(Ct);
        }

        (await api.SendJsonAsync(HttpMethod.Post, $"/api/dashboard/client/{provider}/ban", admin, new JsonObject { ["ban_reason"] = "Not a client" })).Status
            .Should().Be(HttpStatusCode.NotFound, "only client accounts");
        (await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/client/99999999/unban", admin)).Status.Should().Be(HttpStatusCode.NotFound);

        var accountant = await api.TokenForAsync(u => u.Email == "accountant@ewan.test");
        (await api.SendJsonAsync(HttpMethod.Post, $"/api/dashboard/client/{id}/ban", accountant, new JsonObject { ["ban_reason"] = "Not allowed" })).Status
            .Should().Be(HttpStatusCode.Forbidden, "the accountant reads clients but has no client.ban");
        (await api.SendJsonAsync(HttpMethod.Post, $"/api/dashboard/client/{id}/unban", accountant)).Status.Should().Be(HttpStatusCode.Forbidden);

        await using (var db = api.CreateContext())
        {
            (await db.Users.AsNoTracking().Where(u => u.Id == id || u.Id == provider).AnyAsync(u => u.IsBanned, Ct)).Should().BeFalse("nothing refused was saved");
        }

        var providers = (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/provider", admin)).Body["data"]!.AsArray();
        providers.Should().NotBeEmpty().And.OnlyContain(p => !p!.AsObject().ContainsKey("is_ban"), "the shared list resource is unchanged outside the client lists");
    }
}
