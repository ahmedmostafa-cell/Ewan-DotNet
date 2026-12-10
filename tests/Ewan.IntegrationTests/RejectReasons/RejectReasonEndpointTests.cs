using System.Net;
using System.Text.Json.Nodes;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Countries;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.RejectReasons;

/// <summary>S-025 behaviour: reject reasons — substring search, partial updates, nested category, FE-8, delete keeps orders.</summary>
[Trait("Category", "S025")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class RejectReasonEndpointTests(CountriesApiFixture api) : IClassFixture<CountriesApiFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<string> Admin() => api.TokenForAsync(u => u.Email == "superadmin@ewan.test");

    [Fact]
    public async Task Lists_search_substrings_newest_first_and_all_is_id_order()
    {
        var token = await Admin();
        var page = await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/reject_reason", token);
        page.Body["meta"]!["per_page"]!.GetValue<int>().Should().Be(15);
        var ids = page.Body["data"]!.AsArray().Select(r => r!["id"]!.GetValue<long>()).ToList();
        ids.Should().BeInDescendingOrder();
        var first = page.Body["data"]![0]!;
        first.AsObject().Select(p => p.Key).Should().Equal("id", "name", "type", "category", "desc", "created_at", "ar", "en");
        first["ar"]!.AsObject().Select(p => p.Key).Should().Equal("name", "desc");

        var name = first["name"]!.GetValue<string>();
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/reject_reason?keyword=" + Uri.EscapeDataString(name[1..^1]), token)).Body["data"]!.AsArray()
            .Select(r => r!["id"]!.GetValue<long>()).Should().Contain(ids[0], "the keyword is wrapped in %…%");
        var arabic = first["ar"]!["name"]!.GetValue<string>();
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/reject_reason?keyword=" + Uri.EscapeDataString(arabic), token)).Body["data"]!.AsArray()
            .Select(r => r!["id"]!.GetValue<long>()).Should().Contain(ids[0], "any locale's name matches");
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/reject_reason?keyword=0", token)).Body["meta"]!["total"]!.GetValue<int>()
            .Should().Be(page.Body["meta"]!["total"]!.GetValue<int>(), "a falsy keyword is ignored");

        var all = await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/all_reject_reason", token);
        all.Body.AsObject().Select(p => p.Key).Should().Equal("data", "status", "message");
        all.Body["data"]!.AsArray().Select(r => r!["id"]!.GetValue<long>()).Should().BeInAscendingOrder().And.HaveCount(page.Body["meta"]!["total"]!.GetValue<int>());

        var arabicShow = await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/reject_reason/{ids[0]}", token, locale: "ar");
        arabicShow.Body["data"]!["name"]!.GetValue<string>().Should().Be(arabic, "name follows the request locale");
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/reject_reason/999999", token)).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Writes_are_partial_nest_the_category_and_delete_keeps_orders()
    {
        var token = await Admin();
        long category;
        await using (var db = api.CreateContext())
        {
            category = await db.Categories.OrderBy(c => c.Id).Select(c => c.Id).FirstAsync(Ct);
        }

        var body = new JsonObject
        {
            ["type"] = "client",
            ["category_id"] = category,
            ["ar"] = new JsonObject { ["name"] = "سبب جديد", ["desc"] = "وصف" },
            ["en"] = new JsonObject { ["name"] = "New reason", ["desc"] = "Text" },
        };
        var created = await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/reject_reason", token, body);
        created.Status.Should().Be(HttpStatusCode.OK, "the store is a hand-built response()->json");
        created.Body.AsObject().Select(p => p.Key).Should().Equal("data", "status", "message");
        var data = created.Body["data"]!;
        data["category"]!["id"]!.GetValue<long>().Should().Be(category);
        data["desc"]!.GetValue<string>().Should().Be("Text");
        var id = data["id"]!.GetValue<long>();

        var patched = (await api.SendJsonAsync(HttpMethod.Patch, $"/api/dashboard/reject_reason/{id}", token,
            new JsonObject { ["type"] = null, ["en"] = new JsonObject { ["desc"] = null } })).Body["data"]!;
        patched["type"].Should().BeNull();
        patched["desc"].Should().BeNull();
        patched["en"]!["name"]!.GetValue<string>().Should().Be("New reason", "only the sent fields change");
        patched["ar"]!["desc"]!.GetValue<string>().Should().Be("وصف");
        patched["category"]!["id"]!.GetValue<long>().Should().Be(category);

        var unlinked = await api.SendJsonAsync(HttpMethod.Patch, $"/api/dashboard/reject_reason/{id}", token, new JsonObject { ["category_id"] = null });
        unlinked.Body["data"]!["category"].Should().BeNull();
        unlinked.Body["message"]!.GetValue<string>().Should().Be("update successfully");

        var cleared = await api.SendJsonAsync(HttpMethod.Patch, $"/api/dashboard/reject_reason/{id}", token, new JsonObject { ["ar"] = new JsonObject { ["name"] = "" } });
        cleared.Status.Should().Be(HttpStatusCode.UnprocessableEntity, "FE-8: Laravel writes NULL into a NOT NULL name (500)");
        cleared.Body["status"]!.GetValue<string>().Should().Be("fail");
        (await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/reject_reason/{id}", token, locale: "ar")).Body["data"]!["name"]!.GetValue<string>()
            .Should().Be("سبب جديد", "nothing was saved");

        (await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/reject_reason", token, new JsonObject { ["type"] = "admin", ["category_id"] = 999999 })).Body["errors"]!.AsObject()
            .Select(e => e.Key).Should().Equal("type", "category_id", "ar.name", "en.name");
        (await api.SendJsonAsync(HttpMethod.Patch, "/api/dashboard/reject_reason/999999", token, new JsonObject { ["type"] = "admin" })).Status
            .Should().Be(HttpStatusCode.UnprocessableEntity, "the FormRequest validates before findOrFail");
        (await api.SendJsonAsync(HttpMethod.Patch, "/api/dashboard/reject_reason/999999", token, new JsonObject())).Status.Should().Be(HttpStatusCode.NotFound);

        long used;
        List<long> orders;
        await using (var db = api.CreateContext())
        {
            used = await db.Orders.Where(o => o.RejectReasonId != null).Select(o => o.RejectReasonId!.Value).FirstAsync(Ct);
            orders = await db.Orders.Where(o => o.RejectReasonId == used).Select(o => o.Id).ToListAsync(Ct);
        }

        var deleted = await api.SendJsonAsync(HttpMethod.Delete, $"/api/dashboard/reject_reason/{used}", token);
        deleted.Body.AsObject().Select(p => p.Key).Should().Equal("data", "status", "message");
        await using (var db = api.CreateContext())
        {
            (await db.RejectReasons.AnyAsync(r => r.Id == used, Ct)).Should().BeFalse();
            var kept = await db.Orders.Where(o => orders.Contains(o.Id)).ToListAsync(Ct);
            kept.Should().HaveCount(orders.Count).And.OnlyContain(o => o.RejectReasonId == null && o.RejectReason != null, "orders keep their reason text (ON DELETE SET NULL)");
        }

        (await api.SendJsonAsync(HttpMethod.Delete, $"/api/dashboard/reject_reason/{used}", token)).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("GET", "/api/dashboard/reject_reason")]
    [InlineData("GET", "/api/dashboard/all_reject_reason")]
    [InlineData("POST", "/api/dashboard/reject_reason")]
    [InlineData("GET", "/api/dashboard/reject_reason/1")]
    [InlineData("PUT", "/api/dashboard/reject_reason/1")]
    [InlineData("DELETE", "/api/dashboard/reject_reason/1")]
    public async Task Routes_need_staff_with_the_permission(string method, string path)
    {
        (await api.SendJsonAsync(new HttpMethod(method), path)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await api.SendJsonAsync(new HttpMethod(method), path, await api.TokenForAsync(u => u.Email == "accountant@ewan.test"))).Status.Should().Be(HttpStatusCode.Forbidden);
        (await api.SendJsonAsync(new HttpMethod(method), path, await api.TokenForAsync(u => u.AccountType == AccountTypes.Client))).Status.Should().Be(HttpStatusCode.Unauthorized, "Q-05 (F305): an account the dashboard does not serve is told it is signed out");
    }
}
