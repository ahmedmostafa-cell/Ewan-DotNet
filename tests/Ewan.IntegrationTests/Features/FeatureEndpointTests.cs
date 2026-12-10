using System.Net;
using System.Text.Json.Nodes;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Countries;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Features;

/// <summary>S-024 behaviour: features and their values — search, uniqueness, value upserts, category links, deletes, permissions.</summary>
[Trait("Category", "S024")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class FeatureEndpointTests(CountriesApiFixture api) : IClassFixture<CountriesApiFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<string> Admin() => api.TokenForAsync(u => u.Email == "superadmin@ewan.test");

    [Fact]
    public async Task List_searches_part_of_names_and_show_prints_values()
    {
        var token = await Admin();
        var page = await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/feature", token);
        page.Body["meta"]!["per_page"]!.GetValue<int>().Should().Be(15);
        var first = page.Body["data"]![0]!;
        first.AsObject().Select(p => p.Key).Should().Equal("id", "name", "is_active", "ordering", "categories");
        var name = first["name"]!.GetValue<string>();
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/feature?keyword=" + Uri.EscapeDataString(name), token)).Body["data"]!.AsArray()
            .Select(f => f!["name"]!.GetValue<string>()).Should().Contain(name);
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/feature?keyword=" + Uri.EscapeDataString(name[..3]), token)).Body["data"]!.AsArray()
            .Select(f => f!["name"]!.GetValue<string>()).Should().Contain(name, "Q-03 (F414): part of the name matches (Laravel: whole name only)");
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/feature?keyword=0", token)).Body["meta"]!["total"]!.GetValue<int>()
            .Should().Be(page.Body["meta"]!["total"]!.GetValue<int>(), "a falsy keyword is ignored");

        var shown = (await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/feature/{first["id"]}", token)).Body["data"]!;
        shown.AsObject().Select(p => p.Key).Should().Equal("id", "name", "is_active", "ordering", "categories", "values", "ar", "en");
        var ids = shown["values"]!.AsArray().Select(v => v!["id"]!.GetValue<long>()).ToList();
        ids.Should().NotBeEmpty().And.BeInAscendingOrder();
        shown["values"]![0]!.AsObject().Select(p => p.Key).Should().Equal("id", "value", "ar", "en");
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/feature/999999", token)).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Writes_follow_feature_request_and_upsert_values()
    {
        var token = await Admin();
        long category, other;
        string taken;
        await using (var db = api.CreateContext())
        {
            category = await db.Categories.OrderBy(c => c.Id).Select(c => c.Id).FirstAsync(Ct);
            other = await db.Categories.OrderBy(c => c.Id).Where(c => c.Id != category).Select(c => c.Id).FirstAsync(Ct);
            taken = await db.Features.SelectMany(f => f.Translations).Where(t => t.Locale == "ar").Select(t => t.Name!).FirstAsync(Ct);
        }

        var clash = await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/feature", token, Body(category, taken, "النسج", ("Plain", "سادة")));
        clash.Body["errors"]!.AsObject().Select(e => e.Key).Should().Equal(["en.name"], "a name is unique across both locales");

        var created = await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/feature", token, Body(category, "Weave", "النسج", ("Plain", "سادة")));
        created.Status.Should().Be(HttpStatusCode.OK, "Laravel's feature store is response()->json, not a resource");
        created.Body["message"]!.GetValue<string>().Should().Be("added successfully");
        var data = created.Body["data"]!;
        var id = data["id"]!.GetValue<long>();
        data["categories"]!.AsArray().Select(c => c!["id"]!.GetValue<long>()).Should().Equal(category);
        var plain = data["values"]![0]!["id"]!.GetValue<long>();

        var added = await api.SendJsonAsync(HttpMethod.Post, $"/api/dashboard/feature/{id}/values", token, new JsonObject { ["values"] = Values(("Twill", "تويل")) });
        added.Body["data"]!["values"]!.AsArray().Select(v => v!["en"]!["value"]!.GetValue<string>()).Should().Equal("Plain", "Twill");
        (await api.SendJsonAsync(HttpMethod.Post, $"/api/dashboard/feature/{id}/values", token, new JsonObject())).Status
            .Should().Be(HttpStatusCode.UnprocessableEntity, "FE-7: no values is the fail body, not Laravel's 500");

        var update = new JsonObject
        {
            ["is_active"] = 0,
            ["ordering"] = 90,
            ["category_ids"] = new JsonArray(other),
            ["en"] = new JsonObject { ["name"] = "Weaving" },
            ["values"] = new JsonArray(
                new JsonObject { ["value_id"] = plain, ["en"] = new JsonObject { ["value"] = "Plain weave" } },
                new JsonObject { ["value_id"] = 999999, ["ar"] = new JsonObject { ["value"] = null }, ["en"] = new JsonObject { ["value"] = "Satin" } }),
        };
        var updated = (await api.SendJsonAsync(HttpMethod.Patch, $"/api/dashboard/feature/{id}", token, update)).Body["data"]!;
        updated["is_active"]!.GetValue<bool>().Should().BeFalse();
        updated["ordering"]!.GetValue<int>().Should().Be(90);
        updated["categories"]!.AsArray().Select(c => c!["id"]!.GetValue<long>()).Should().Equal(other);
        updated["ar"]!["name"]!.GetValue<string>().Should().Be("النسج", "only the sent locale changes");
        updated["values"]!.AsArray().Select(v => v!["en"]!["value"]!.GetValue<string>()).Should().Equal("Plain weave", "Twill", "Satin");
        updated["values"]![0]!["ar"]!["value"]!.GetValue<string>().Should().Be("سادة");
        updated["values"]![2]!["ar"]!["value"].Should().BeNull("a null value is nullable on update");

        var kept = await api.SendJsonAsync(HttpMethod.Patch, $"/api/dashboard/feature/{id}", token, new JsonObject { ["values"] = Values(("Leno", "لينو")), ["category_ids"] = new JsonArray() });
        kept.Body["data"]!["categories"]!.AsArray().Select(c => c!["id"]!.GetValue<long>()).Should().Equal([other], "an empty category_ids does not sync");
        var noValues = await api.SendJsonAsync(HttpMethod.Patch, $"/api/dashboard/feature/{id}", token, new JsonObject { ["en"] = new JsonObject { ["name"] = "Lost" } });
        noValues.Status.Should().Be(HttpStatusCode.UnprocessableEntity, "Laravel's foreach over a missing list fails the update");
        noValues.Body["status"]!.GetValue<string>().Should().Be("fail");
        (await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/feature/{id}", token)).Body["data"]!["en"]!["name"]!.GetValue<string>().Should().Be("Weaving", "nothing was saved");
        (await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/feature", token, Body(category, "Other", "آخر", ("x", "س"), ordering: 90))).Body["errors"]!.AsObject()
            .Select(e => e.Key).Should().Equal("ordering");
        (await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/feature", token, Body(category, "Unordered", "بلا", ("x", "س"), ordering: "abc"))).Body["data"]!["ordering"]!
            .GetValue<int>().Should().Be(0, "a non-number ordering is 0, which never clashes");

        (await api.SendJsonAsync(HttpMethod.Delete, $"/api/dashboard/feature/{id}/values/{plain}", token)).Body["status"]!.GetValue<string>().Should().Be("success");
        (await api.SendJsonAsync(HttpMethod.Delete, $"/api/dashboard/feature/{id}/values/{plain}", token)).Status.Should().Be(HttpStatusCode.NotFound);
        long foreign;
        await using (var db = api.CreateContext())
        {
            foreign = await db.FeatureValues.Where(v => v.FeatureId != id).Select(v => v.Id).FirstAsync(Ct);
        }

        (await api.SendJsonAsync(HttpMethod.Delete, $"/api/dashboard/feature/{id}/values/{foreign}", token)).Status.Should().Be(HttpStatusCode.NotFound, "the value must belong to the feature");
        (await api.SendJsonAsync(HttpMethod.Delete, $"/api/dashboard/feature/{id}", token)).Body["messages"]!.GetValue<string>().Should().Be("deleted successfully");
        await using (var db = api.CreateContext())
        {
            (await db.FeatureValues.AnyAsync(v => v.FeatureId == id, Ct)).Should().BeFalse("values go with the feature");
            (await db.CategoryFeatures.AnyAsync(cf => cf.FeatureId == id, Ct)).Should().BeFalse();
        }

        (await api.SendJsonAsync(HttpMethod.Delete, $"/api/dashboard/feature/{id}", token)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendJsonAsync(HttpMethod.Patch, $"/api/dashboard/feature/{id}", token, new JsonObject())).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendJsonAsync(HttpMethod.Post, $"/api/dashboard/feature/{id}/values", token, new JsonObject())).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("GET", "/api/dashboard/feature")]
    [InlineData("POST", "/api/dashboard/feature")]
    [InlineData("GET", "/api/dashboard/feature/1")]
    [InlineData("PUT", "/api/dashboard/feature/1")]
    [InlineData("DELETE", "/api/dashboard/feature/1")]
    [InlineData("POST", "/api/dashboard/feature/1/values")]
    [InlineData("DELETE", "/api/dashboard/feature/1/values/1")]
    public async Task Routes_need_staff_with_the_permission(string method, string path)
    {
        (await api.SendJsonAsync(new HttpMethod(method), path)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await api.SendJsonAsync(new HttpMethod(method), path, await api.TokenForAsync(u => u.Email == "accountant@ewan.test"))).Status.Should().Be(HttpStatusCode.Forbidden);
        (await api.SendJsonAsync(new HttpMethod(method), path, await api.TokenForAsync(u => u.AccountType == AccountTypes.Client))).Status.Should().Be(HttpStatusCode.Unauthorized, "Q-05 (F305): an account the dashboard does not serve is told it is signed out");
    }

    private static JsonObject Body(long category, string en, string ar, (string En, string Ar) value, JsonNode? ordering = null)
    {
        var body = new JsonObject
        {
            ["category_ids"] = new JsonArray(category),
            ["is_active"] = 1,
            ["values"] = Values(value),
            ["ar"] = new JsonObject { ["name"] = ar },
            ["en"] = new JsonObject { ["name"] = en },
        };
        if (ordering is not null)
        {
            body["ordering"] = ordering;
        }

        return body;
    }

    private static JsonArray Values(params (string En, string Ar)[] values) =>
        new(values.Select(v => (JsonNode?)new JsonObject { ["ar"] = new JsonObject { ["value"] = v.Ar }, ["en"] = new JsonObject { ["value"] = v.En } }).ToArray());
}
