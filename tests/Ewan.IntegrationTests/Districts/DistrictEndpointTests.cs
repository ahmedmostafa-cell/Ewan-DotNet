using System.Net;
using System.Text.Json.Nodes;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Countries;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Districts;

/// <summary>S-018 behaviour on the new schema: provider list, paging + filters, writes, partial update, deletes, permissions.</summary>
[Trait("Category", "S018")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class DistrictEndpointTests(CountriesApiFixture api) : IClassFixture<CountriesApiFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Provider_lists_a_citys_districts_latest_first()
    {
        var list = await api.SendJsonAsync(HttpMethod.Get, "/api/provider/city/1/districts", locale: "ar");

        var items = list.Body["data"]!.AsArray();
        items.Should().HaveCount(3);
        items[0]!.AsObject().Select(p => p.Key).Should().Equal("id", "name");
        items.Select(d => d!["id"]!.GetValue<long>()).Should().BeInDescendingOrder("latest() — seeded together, ties go to the higher id");
        (await api.SendJsonAsync(HttpMethod.Get, "/api/provider/city/999/districts")).Body["data"]!.AsArray().Should().BeEmpty();
        (await api.SendJsonAsync(HttpMethod.Get, "/api/provider/city/x/districts")).Body["data"]!.AsArray().Should().BeEmpty();
    }

    [Fact]
    public async Task Dashboard_reads_filter_by_keyword_and_city_and_show_the_new_fields()
    {
        var token = await Admin();

        var page = await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/districts", token);
        page.Body["meta"]!["per_page"]!.GetValue<int>().Should().Be(10);
        page.Body["data"]![0]!["slug"].Should().BeNull();
        page.Body["data"]!.AsArray().Should().OnlyContain(d => d!["slug"] == null);
        int inCity3;
        await using (var db = api.CreateContext())
        {
            inCity3 = await db.Districts.CountAsync(d => d.CityId == 3, Ct);
        }

        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/districts?city_id=3", token)).Body["meta"]!["total"]!.GetValue<int>().Should().Be(inCity3).And.BeGreaterThan(0);
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/districts?city_id=abc", token)).Body["meta"]!["total"]!.GetValue<int>().Should().Be(0);
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/districts?city_id=0", token)).Body["meta"]!["total"]!.GetValue<int>().Should().BeGreaterThan(3, "\"0\" is falsy: no filter");
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/districts?keyword=al-olaya&city_id=1", token)).Body["meta"]!["total"]!.GetValue<int>().Should().Be(1, "slug matches");
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/districts_without_pagination", token)).Body["data"]!.AsArray().Should().HaveCountGreaterThan(10);

        var shown = (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/districts/1", token)).Body["data"]!;
        shown["city"]!["id"]!.GetValue<long>().Should().Be(1);
        shown["en"]!["slug"]!.GetValue<string>().Should().Be("al-nakheel");
        shown["short_name"]!.GetValue<string>().Should().Be("AN", "seeded short name, stored in the new column");
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/districts/999", token)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/city/1/districts", token)).Body["data"]![0]!["short_name"].Should().NotBeNull("S-017's list now prints the stored short name");
    }

    [Fact]
    public async Task Store_partial_update_and_null_handling()
    {
        var token = await Admin();
        var created = await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/districts", token, new JsonObject
        {
            ["city_id"] = "1",
            ["short_name"] = "HT",
            ["postal_code"] = 12345,
            ["area"] = new JsonArray(P(24.1, 46.1), P(24.2, 46.2), P(24.3, 46.1), P(24.2, 46.0)),
            ["ar"] = new JsonObject { ["name"] = "حطين" },
            ["en"] = new JsonObject { ["name"] = "Hittin", ["slug"] = "hittin" },
        });

        created.Body["message"]!.GetValue<string>().Should().Be("added successfully");
        var id = created.Body["data"]!["id"]!.GetValue<long>();
        created.Body["data"]!["area"]!.AsArray().Should().HaveCount(5);
        created.Body["data"]!["postal_code"]!.GetValue<string>().Should().Be("12345");

        var partial = await api.SendJsonAsync(HttpMethod.Patch, $"/api/dashboard/districts/{id}", token, new JsonObject { ["short_name"] = "HT2" });
        partial.Status.Should().Be(HttpStatusCode.OK, "updates no longer resend every field (Laravel answered 422, FE-5)");
        partial.Body["data"]!["short_name"]!.GetValue<string>().Should().Be("HT2");
        partial.Body["data"]!["en"]!["name"]!.GetValue<string>().Should().Be("Hittin");

        var nulls = await api.SendJsonAsync(HttpMethod.Put, $"/api/dashboard/districts/{id}", token, new JsonObject
        {
            ["city_id"] = null,
            ["area"] = null,
            ["postal_code"] = null,
            ["en"] = new JsonObject { ["name"] = null, ["slug"] = null },
            ["ar"] = new JsonObject { ["slug"] = "hattin" },
        });
        var data = nulls.Body["data"]!;
        data["city"]!["id"]!.GetValue<long>().Should().Be(1);
        data["area"]!.AsArray().Should().HaveCount(5);
        data["postal_code"].Should().BeNull();
        data["en"]!["name"]!.GetValue<string>().Should().Be("Hittin");
        data["en"]!["slug"].Should().BeNull();
        data["ar"]!["slug"]!.GetValue<string>().Should().Be("hattin");

        var moved = await api.SendJsonAsync(HttpMethod.Patch, $"/api/dashboard/districts/{id}", token, new JsonObject { ["city_id"] = 2 });
        moved.Body["data"]!["city"]!["id"]!.GetValue<long>().Should().Be(2);
        var invalid = await api.SendJsonAsync(HttpMethod.Patch, $"/api/dashboard/districts/{id}", token, new JsonObject { ["city_id"] = "x" });
        invalid.Status.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Destroy_removes_unused_districts_and_refuses_used_ones()
    {
        var token = await Admin();
        var created = await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/districts", token, new JsonObject
        {
            ["city_id"] = 2,
            ["ar"] = new JsonObject { ["name"] = "حي مؤقت" },
            ["en"] = new JsonObject { ["name"] = "Temp" },
        });
        (await api.SendJsonAsync(HttpMethod.Delete, $"/api/dashboard/districts/{created.Body["data"]!["id"]}", token)).Body["status"]!.GetValue<string>().Should().Be("success");

        var used = (await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/districts", token, new JsonObject
        {
            ["city_id"] = 2,
            ["ar"] = new JsonObject { ["name"] = "حي مستخدم" },
            ["en"] = new JsonObject { ["name"] = "Used" },
        })).Body["data"]!["id"]!.GetValue<long>();
        await using (var db = api.CreateContext())
        {
            var provider = await db.Providers.OrderBy(p => p.Id).FirstAsync(Ct);
            provider.DistrictId = used;
            await db.SaveChangesAsync(Ct);
        }

        var refused = await api.SendJsonAsync(HttpMethod.Delete, $"/api/dashboard/districts/{used}", token);
        refused.Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        refused.Body["status"]!.GetValue<string>().Should().Be("fail");
        (await api.SendJsonAsync(HttpMethod.Delete, "/api/dashboard/districts/999999", token)).Status.Should().Be(HttpStatusCode.NotFound);
    }

    // F-04 decision 5: the read-only lookup lists (pickers, filters) are staff routes, tested in VendorStatementTests.
    [Theory]
    [InlineData("GET", "/api/dashboard/districts")]
    [InlineData("POST", "/api/dashboard/districts")]
    [InlineData("GET", "/api/dashboard/districts/1")]
    [InlineData("PUT", "/api/dashboard/districts/1")]
    [InlineData("PATCH", "/api/dashboard/districts/1")]
    [InlineData("DELETE", "/api/dashboard/districts/1")]
    public async Task Dashboard_routes_need_staff_with_the_districts_permission(string method, string path)
    {
        (await api.SendJsonAsync(new HttpMethod(method), path)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await api.SendJsonAsync(new HttpMethod(method), path, await api.TokenForAsync(u => u.Email == "accountant@ewan.test"))).Status.Should().Be(HttpStatusCode.Forbidden);
        (await api.SendJsonAsync(new HttpMethod(method), path, await api.TokenForAsync(u => u.AccountType == AccountTypes.Client))).Status.Should().Be(HttpStatusCode.Unauthorized, "Q-05 (F305): an account the dashboard does not serve is told it is signed out");
    }

    private Task<string> Admin() => api.TokenForAsync(u => u.Email == "superadmin@ewan.test");

    private static JsonObject P(double lat, double lng) => new() { ["lat"] = lat, ["lng"] = lng };
}
