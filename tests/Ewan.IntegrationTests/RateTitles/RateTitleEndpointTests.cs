using System.Net;
using System.Text.Json.Nodes;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Countries;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.RateTitles;

/// <summary>S-025 behaviour: rate titles — latest first, 201 on store, update of a missing id is the fail body, delete keeps ratings.</summary>
[Trait("Category", "S025")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class RateTitleEndpointTests(CountriesApiFixture api) : IClassFixture<CountriesApiFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<string> Admin() => api.TokenForAsync(u => u.Email == "superadmin@ewan.test");

    [Fact]
    public async Task Rate_titles_store_201_update_200_and_delete_keeps_ratings()
    {
        var token = await Admin();
        var created = await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/rate_titles", token, Body("Price", "السعر"));
        created.Status.Should().Be(HttpStatusCode.Created, "RateTitleResource::make of a model created in this request");
        created.Body["message"]!.GetValue<string>().Should().Be("added successfully");
        var data = created.Body["data"]!;
        data.AsObject().Select(p => p.Key).Should().Equal("id", "created_at", "ar", "en");
        data["created_at"]!.GetValue<string>().Should().MatchRegex(@"^\d{4}-\d{2}-\d{2}$");
        data["en"]!["title"]!.GetValue<string>().Should().Be("Price");
        var id = data["id"]!.GetValue<long>();

        var list = await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/rate_titles", token);
        list.Body["meta"]!["per_page"]!.GetValue<int>().Should().Be(15);
        list.Body["data"]![0]!["id"]!.GetValue<long>().Should().Be(id, "latest() first");

        var updated = await api.SendJsonAsync(HttpMethod.Patch, $"/api/dashboard/rate_titles/{id}", token, Body("Value", "القيمة"));
        updated.Status.Should().Be(HttpStatusCode.OK);
        updated.Body["message"]!.GetValue<string>().Should().Be("update successfully");
        updated.Body["data"]!["ar"]!["title"]!.GetValue<string>().Should().Be("القيمة");

        var missing = await api.SendJsonAsync(HttpMethod.Put, "/api/dashboard/rate_titles/999999", token, Body("Value", "القيمة"));
        missing.Status.Should().Be(HttpStatusCode.UnprocessableEntity, "Laravel's findOrFail runs inside the try");
        missing.Body["status"]!.GetValue<string>().Should().Be("fail");
        (await api.SendJsonAsync(HttpMethod.Patch, "/api/dashboard/rate_titles/999999", token, new JsonObject())).Body["errors"]!.AsObject()
            .Select(e => e.Key).Should().Equal(["ar.title", "en.title"], "the FormRequest validates before the lookup");
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/rate_titles/999999", token)).Status.Should().Be(HttpStatusCode.NotFound);

        long used;
        List<long> ratings;
        await using (var db = api.CreateContext())
        {
            used = await db.Ratings.Where(r => r.RateTitleId != null).Select(r => r.RateTitleId!.Value).FirstAsync(Ct);
            ratings = await db.Ratings.Where(r => r.RateTitleId == used).Select(r => r.Id).ToListAsync(Ct);
        }

        var deleted = await api.SendJsonAsync(HttpMethod.Delete, $"/api/dashboard/rate_titles/{used}", token);
        deleted.Body.AsObject().Select(p => p.Key).Should().Equal("status", "data", "messages");
        await using (var db = api.CreateContext())
        {
            (await db.RateTitles.AnyAsync(r => r.Id == used, Ct)).Should().BeFalse();
            (await db.Ratings.Where(r => ratings.Contains(r.Id)).Select(r => r.RateTitleId).ToListAsync(Ct)).Should()
                .HaveCount(ratings.Count).And.OnlyContain(t => t == null, "ratings stay, with a null title (ON DELETE SET NULL)");
        }

        (await api.SendJsonAsync(HttpMethod.Delete, $"/api/dashboard/rate_titles/{used}", token)).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("GET", "/api/dashboard/rate_titles")]
    [InlineData("POST", "/api/dashboard/rate_titles")]
    [InlineData("GET", "/api/dashboard/rate_titles/1")]
    [InlineData("PATCH", "/api/dashboard/rate_titles/1")]
    [InlineData("DELETE", "/api/dashboard/rate_titles/1")]
    public async Task Routes_need_staff_with_the_permission(string method, string path)
    {
        (await api.SendJsonAsync(new HttpMethod(method), path)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await api.SendJsonAsync(new HttpMethod(method), path, await api.TokenForAsync(u => u.Email == "accountant@ewan.test"))).Status.Should().Be(HttpStatusCode.Forbidden);
        (await api.SendJsonAsync(new HttpMethod(method), path, await api.TokenForAsync(u => u.AccountType == AccountTypes.Client))).Status.Should().Be(HttpStatusCode.Unauthorized, "Q-05 (F305): an account the dashboard does not serve is told it is signed out");
    }

    private static JsonObject Body(string en, string ar) => new()
    {
        ["ar"] = new JsonObject { ["title"] = ar },
        ["en"] = new JsonObject { ["title"] = en },
    };
}
