using System.Net;
using System.Text.Json.Nodes;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Countries;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Cities;

/// <summary>S-017 behaviour on the new schema: app lists, dashboard paging, writes, conditional rules, deletes, permissions.</summary>
[Trait("Category", "S017")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class CityEndpointTests(CountriesApiFixture api) : IClassFixture<CountriesApiFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Apps_list_cities_of_a_country_and_all_cities()
    {
        var saudi = await api.SendJsonAsync(HttpMethod.Get, "/api/client/country/1/cities", locale: "ar");
        saudi.Body["data"]!.AsArray().Select(c => c!["name"]!.GetValue<string>()).Should().Contain("الرياض");
        saudi.Body["data"]![0]!.AsObject().Select(p => p.Key).Should().Equal("id", "name");
        saudi.Body["data"]!.AsArray().Select(c => c!["id"]!.GetValue<long>()).Where(id => id <= 4).Should().BeInDescendingOrder("latest() — seeded together, so ties go to the higher id");
        (await api.SendJsonAsync(HttpMethod.Get, "/api/provider/country/1/cities")).Body["data"]!.AsArray().Should().HaveCount(saudi.Body["data"]!.AsArray().Count);
        (await api.SendJsonAsync(HttpMethod.Get, "/api/client/country/999/cities")).Body["data"]!.AsArray().Should().BeEmpty("no 404 for an unknown country");
        (await api.SendJsonAsync(HttpMethod.Get, "/api/client/country/abc/cities")).Body["data"]!.AsArray().Should().BeEmpty();
        (await api.SendJsonAsync(HttpMethod.Get, "/api/client/all_cities")).Body["data"]!.AsArray().Should().HaveCountGreaterThanOrEqualTo(6);
    }

    [Fact]
    public async Task Dashboard_reads_page_by_ten_show_with_country_and_list_districts()
    {
        var token = await Admin();

        var page = await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/cities", token);
        page.Body["meta"]!["per_page"]!.GetValue<int>().Should().Be(10);
        page.Body["data"]![0]!["slug"].Should().BeNull();
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/cities?keyword=Jedd", token)).Body["data"]!.AsArray().Should().ContainSingle();
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/cities?keyword=jeddah", token)).Body["data"]!.AsArray().Should().ContainSingle("slug matches");
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/cities_without_pagination", token)).Body["data"]!.AsArray().Should().HaveCountGreaterThanOrEqualTo(6);

        var riyadh = (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/cities/1", token)).Body["data"]!;
        riyadh["country"]!["id"]!.GetValue<long>().Should().Be(1);
        riyadh["en"]!["name"]!.GetValue<string>().Should().Be("Riyadh");
        riyadh["shipping_price"]!.ToJsonString().Should().Be("25");
        var districts = (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/city/1/districts", token)).Body["data"]!.AsArray();
        districts.Should().HaveCount(3);
        districts[0]!["city"]!["id"]!.GetValue<long>().Should().Be(1);
        districts[0]!["slug"].Should().BeNull();
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/cities/999", token)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/city/999/districts", token)).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    [Trait("Category", "Z01")]
    public async Task Dashboard_list_names_each_citys_country_and_filters_by_country()
    {
        var token = await api.TokenForAsync(u => u.Email == "superadmin@ewan.test");
        async Task<List<long>> CountriesAsync(string query) =>
            [.. (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/cities" + query, token)).Body["data"]!.AsArray().Select(c => c!["country_id"]!.GetValue<long>())];

        (await CountriesAsync("")).Should().NotBeEmpty();
        (await CountriesAsync("?country_id=1")).Should().NotBeEmpty().And.OnlyContain(id => id == 1);
        (await CountriesAsync("?country_id=")).Should().NotBeEmpty("an empty filter is no filter");
        (await CountriesAsync("?country_id=999999")).Should().BeEmpty();
        (await CountriesAsync("?country_id=abc")).Should().BeEmpty("an unreadable id matches nothing");
    }

    [Fact]
    public async Task Store_and_update_apply_validated_fields()
    {
        var token = await Admin();
        var created = await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/cities", token, new JsonObject
        {
            ["country_id"] = 1,
            ["shipping_price"] = "12.5",
            ["postal_code"] = 12345,
            ["short_name"] = "TBK",
            ["area"] = Area(),
            ["ar"] = new JsonObject { ["name"] = "تبوك" },
            ["en"] = new JsonObject { ["name"] = "Tabuk", ["slug"] = "tabuk" },
        });

        created.Status.Should().Be(HttpStatusCode.OK);
        created.Body["message"]!.GetValue<string>().Should().Be("added successfully");
        var data = created.Body["data"]!;
        data["is_shapping"]!.GetValue<bool>().Should().BeTrue("cities.is_shipping defaults to 1");
        data["shipping_price"]!.ToJsonString().Should().Be("12.5");
        data["postal_code"]!.GetValue<string>().Should().Be("12345");
        data["area"]!.AsArray().Should().HaveCount(5);
        data["en"]!["slug"]!.GetValue<string>().Should().Be("tabuk");
        var id = data["id"]!.GetValue<long>();

        var updated = await api.SendJsonAsync(HttpMethod.Patch, $"/api/dashboard/cities/{id}", token, new JsonObject
        {
            ["is_shipping"] = 0,
            ["country_id"] = null,
            ["area"] = null,
            ["postal_code"] = null,
            ["en"] = new JsonObject { ["name"] = null, ["slug"] = null },
        });

        updated.Body["message"]!.GetValue<string>().Should().Be("update successfully");
        var after = updated.Body["data"]!;
        after["is_shapping"]!.GetValue<bool>().Should().BeFalse();
        after["country"]!["id"]!.GetValue<long>().Should().Be(1, "an explicit null keeps the required country (FE-4)");
        after["area"]!.AsArray().Should().HaveCount(5, "a null area is ignored by setAreaAttribute");
        after["postal_code"].Should().BeNull();
        after["en"]!["name"]!.GetValue<string>().Should().Be("Tabuk");
        after["en"]!["slug"].Should().BeNull();

        var moved = await api.SendJsonAsync(HttpMethod.Put, $"/api/dashboard/cities/{id}", token, new JsonObject { ["country_id"] = "2", ["ar"] = new JsonObject { ["slug"] = "tbk" } });
        moved.Body["data"]!["country"]!["id"]!.GetValue<long>().Should().Be(2);
        moved.Body["data"]!["ar"]!["slug"]!.GetValue<string>().Should().Be("tbk");
    }

    [Fact]
    public async Task Shipping_price_is_required_only_when_shipping_is_per_city_and_on()
    {
        var token = await Admin();
        var city = new JsonObject { ["country_id"] = 1, ["ar"] = new JsonObject { ["name"] = "أبها" }, ["en"] = new JsonObject { ["name"] = "Abha" } };

        var refused = await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/cities", token, With(city, "is_shipping", "1"));
        refused.Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        refused.Body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("shipping_price");
        (await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/cities", token, With(city, "is_shipping", "0"))).Status.Should().Be(HttpStatusCode.OK);

        await using (var db = api.CreateContext())
        {
            await db.Settings.Where(s => s.Key == "shipping_on").ExecuteUpdateAsync(u => u.SetProperty(s => s.Value, "distance"), Ct);
        }

        try
        {
            (await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/cities", token, With(city, "is_shipping", "1"))).Status.Should().Be(HttpStatusCode.OK);
        }
        finally
        {
            await using var db = api.CreateContext();
            await db.Settings.Where(s => s.Key == "shipping_on").ExecuteUpdateAsync(u => u.SetProperty(s => s.Value, "city"), Ct);
        }

        var unknown = await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/cities", token, With(city, "country_id", "999"));
        unknown.Body["errors"]!["country_id"]![0]!.GetValue<string>().Should().EndWith("is invalid.");
        (await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/cities", token, With(city, "country_id", "x1"))).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Destroy_removes_unused_cities_and_refuses_used_ones()
    {
        var token = await Admin();
        var created = await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/cities", token, new JsonObject
        {
            ["country_id"] = 2,
            ["is_shipping"] = 0,
            ["ar"] = new JsonObject { ["name"] = "الأقصر" },
            ["en"] = new JsonObject { ["name"] = "Luxor" },
        });

        (await api.SendJsonAsync(HttpMethod.Delete, $"/api/dashboard/cities/{created.Body["data"]!["id"]}", token)).Body["status"]!.GetValue<string>().Should().Be("success");
        var refused = await api.SendJsonAsync(HttpMethod.Delete, "/api/dashboard/cities/1", token);
        refused.Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        refused.Body["status"]!.GetValue<string>().Should().Be("fail");
        (await api.SendJsonAsync(HttpMethod.Delete, "/api/dashboard/cities/999", token)).Status.Should().Be(HttpStatusCode.NotFound);
        await using var db = api.CreateContext();
        (await db.Cities.AnyAsync(c => c.Id == 1, Ct)).Should().BeTrue();
    }

    // F-04 decision 5: the read-only lookup lists (pickers, filters) are staff routes, tested in VendorStatementTests.
    [Theory]
    [InlineData("GET", "/api/dashboard/cities")]
    [InlineData("POST", "/api/dashboard/cities")]
    [InlineData("GET", "/api/dashboard/cities/1")]
    [InlineData("PUT", "/api/dashboard/cities/1")]
    [InlineData("PATCH", "/api/dashboard/cities/1")]
    [InlineData("DELETE", "/api/dashboard/cities/1")]
    public async Task Dashboard_routes_need_staff_with_the_cities_permission(string method, string path)
    {
        (await api.SendJsonAsync(new HttpMethod(method), path)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await api.SendJsonAsync(new HttpMethod(method), path, await api.TokenForAsync(u => u.Email == "accountant@ewan.test"))).Status.Should().Be(HttpStatusCode.Forbidden);
        (await api.SendJsonAsync(new HttpMethod(method), path, await api.TokenForAsync(u => u.AccountType == AccountTypes.Provider))).Status.Should().Be(HttpStatusCode.Unauthorized, "Q-05 (F305): an account the dashboard does not serve is told it is signed out");
    }

    private Task<string> Admin() => api.TokenForAsync(u => u.Email == "superadmin@ewan.test");

    private static JsonArray Area() => new(
        new JsonObject { ["lat"] = 28.3, ["lng"] = 36.5 }, new JsonObject { ["lat"] = 28.4, ["lng"] = 36.6 },
        new JsonObject { ["lat"] = 28.5, ["lng"] = 36.5 }, new JsonObject { ["lat"] = 28.4, ["lng"] = 36.4 });

    private static JsonObject With(JsonObject template, string key, string value)
    {
        var copy = template.DeepClone().AsObject();
        copy[key] = value;
        return copy;
    }
}
