using System.Net;
using System.Text.Json.Nodes;
using Ewan.Application.Features.Content;
using Ewan.Application.Storage;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Countries;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Ewan.IntegrationTests.Content;

/// <summary>S-019 behaviour: about/terms/privacy on one table — kinds stay apart, per-kind rules and resources, images.</summary>
[Trait("Category", "S019")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class ContentEndpointTests(CountriesApiFixture api) : IClassFixture<CountriesApiFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("about", "about")]
    [InlineData("terms", "terms")]
    [InlineData("privacy", "privacy")]
    public async Task Each_kind_lists_latest_first_and_shows_only_its_own_blocks(string prefix, string type)
    {
        var token = await Admin();
        long own, other;
        await using (var db = api.CreateContext())
        {
            own = await db.ContentBlocks.Where(b => b.Type == type).OrderBy(b => b.Id).Select(b => b.Id).FirstAsync(Ct);
            other = await db.ContentBlocks.Where(b => b.Type != type).OrderBy(b => b.Id).Select(b => b.Id).FirstAsync(Ct);
        }

        var page = await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/{prefix}", token);
        page.Body["meta"]!["per_page"]!.GetValue<int>().Should().Be(15);
        var ids = page.Body["data"]!.AsArray().Select(c => c!["id"]!.GetValue<long>()).ToList();
        ids.Should().Contain(own).And.NotContain(other);
        (await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/{prefix}/{own}", token)).Status.Should().Be(HttpStatusCode.OK);
        (await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/{prefix}/{other}", token)).Status.Should().Be(HttpStatusCode.NotFound, "ids are shared across kinds");
        (await api.SendJsonAsync(HttpMethod.Delete, $"/api/dashboard/{prefix}/{other}", token)).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Seeded_blocks_list_latest_first()
    {
        var page = await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/about", await Admin());

        page.Body["data"]!.AsArray().Select(c => c!["id"]!.GetValue<long>()).Where(id => id < 100).Should().BeInDescendingOrder("seeded together — ties go to the higher id");
    }

    [Fact]
    public async Task Resources_differ_per_kind_as_in_laravel()
    {
        var token = await Admin();
        var about = await StoreAsync("about", token, image: false);
        var terms = await StoreAsync("terms", token, image: false);
        var privacy = await StoreAsync("privacy", token, image: false);

        about.Status.Should().Be(HttpStatusCode.Created);
        about.Body["data"]!.AsObject().ContainsKey("image").Should().BeFalse("AboutResource has no image");
        terms.Body["data"]!["image"].Should().BeNull("TermResource returns the raw accessor");
        privacy.Body["data"]!["image"]!.GetValue<string>().Should().BeEmpty("PrivacyResource casts to string");
        about.Body["data"]!["images"]!.ToJsonString().Should().Be("[]", "an empty PHP array");

        var aboutList = (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/about", token)).Body["data"]!.AsArray();
        aboutList.Single(c => c!["id"]!.GetValue<long>() == Id(about))!["image"]!.GetValue<string>().Should().BeEmpty();
        var termsList = (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/terms", token)).Body["data"]!.AsArray();
        termsList.Single(c => c!["id"]!.GetValue<long>() == Id(terms))!["image"].Should().BeNull();
    }

    [Fact]
    public async Task Validation_follows_each_request_class()
    {
        var token = await Admin();

        var about = await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/about", token, new JsonObject());
        about.Body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("ar.title", "ar.desc", "en.title", "en.desc");
        var terms = await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/terms", token, new JsonObject());
        terms.Body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("ar.title", "en.title");

        long ordering;
        await using (var db = api.CreateContext())
        {
            ordering = await db.ContentBlocks.Where(b => b.Type == "privacy").Select(b => b.Ordering).FirstAsync(Ct);
        }

        var taken = await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/privacy", token, Block(ordering));
        taken.Body["errors"]!["ordering"]![0]!.GetValue<string>().Should().EndWith("has already been taken.");
        (await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/about", token, Block(ordering))).Status.Should().Be(HttpStatusCode.Created, "orderings are unique within a kind only");
        (await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/privacy", token, Block("x"))).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Images_are_stored_per_locale_replaced_after_save_and_removed_with_the_block()
    {
        var token = await Admin();
        var created = await StoreAsync("terms", token, image: true);
        var images = created.Body["data"]!["images"]!.AsObject();
        images.Select(p => p.Key).Should().Equal("ar", "en");
        var oldAr = api.StoredPath(images["ar"]!.GetValue<string>());
        File.Exists(oldAr).Should().BeTrue();
        created.Body["data"]!["image"]!.GetValue<string>().Should().Be(images["en"]!.GetValue<string>(), "the request locale's image");

        var updated = await api.SendFormAsync(HttpMethod.Post, $"/api/dashboard/terms/{Id(created)}", token, [("_method", "PATCH"), ("en[title]", "Changed")], "ar[image]");
        updated.Body["message"]!.GetValue<string>().Should().Be("update successfully");
        var newAr = api.StoredPath(updated.Body["data"]!["images"]!["ar"]!.GetValue<string>());
        File.Exists(newAr).Should().BeTrue();
        File.Exists(oldAr).Should().Be(newAr == oldAr, "the replaced file is removed");
        updated.Body["data"]!["en"]!["title"]!.GetValue<string>().Should().Be("Changed");

        var enFile = api.StoredPath(updated.Body["data"]!["images"]!["en"]!.GetValue<string>());
        (await api.SendJsonAsync(HttpMethod.Delete, $"/api/dashboard/terms/{Id(created)}", token)).Body["messages"]!.GetValue<string>().Should().Be("deleted successfully");
        File.Exists(newAr).Should().BeFalse();
        File.Exists(enFile).Should().BeFalse();
    }

    [Fact]
    public async Task Updates_keep_required_titles_clear_optional_fields_and_a_missing_id_is_laravels_422()
    {
        var token = await Admin();
        var created = await StoreAsync("about", token, image: false);

        var updated = await api.SendJsonAsync(HttpMethod.Put, $"/api/dashboard/about/{Id(created)}", token, new JsonObject
        {
            ["ordering"] = null,
            ["en"] = new JsonObject { ["title"] = null, ["desc"] = null, ["slug"] = null },
        });
        var en = updated.Body["data"]!["en"]!;
        en["title"]!.GetValue<string>().Should().Be("Title about");
        en["desc"].Should().BeNull();
        en["slug"].Should().BeNull();

        var missing = await api.SendJsonAsync(HttpMethod.Patch, "/api/dashboard/about/999999", token, new JsonObject { ["en"] = new JsonObject { ["title"] = "T" } });
        missing.Status.Should().Be(HttpStatusCode.UnprocessableEntity, "Laravel's update catches findOrFail's exception");
        missing.Body["status"]!.GetValue<string>().Should().Be("fail");
    }

    [Theory]
    [InlineData("about", "about/1")]
    [InlineData("terms", "terms/1")]
    [InlineData("privacy", "privacy/1")]
    public async Task Routes_need_staff_with_the_kinds_permission(string list, string item)
    {
        foreach (var (method, path) in new[] { ("GET", list), ("POST", list), ("GET", item), ("PUT", item), ("PATCH", item), ("DELETE", item) })
        {
            var url = "/api/dashboard/" + path;
            (await api.SendJsonAsync(new HttpMethod(method), url)).Status.Should().Be(HttpStatusCode.Unauthorized);
            (await api.SendJsonAsync(new HttpMethod(method), url, await api.TokenForAsync(u => u.Email == "accountant@ewan.test"))).Status.Should().Be(HttpStatusCode.Forbidden);
            (await api.SendJsonAsync(new HttpMethod(method), url, await api.TokenForAsync(u => u.AccountType == AccountTypes.Client))).Status.Should().Be(HttpStatusCode.Unauthorized, "Q-05 (F305): an account the dashboard does not serve is told it is signed out");
        }
    }

    private Task<string> Admin() => api.TokenForAsync(u => u.Email == "superadmin@ewan.test");

    private Task<(HttpStatusCode Status, JsonNode Body)> StoreAsync(string prefix, string token, bool image) =>
        api.SendFormAsync(HttpMethod.Post, $"/api/dashboard/{prefix}", token,
            [("ar[title]", "عنوان " + prefix), ("ar[desc]", "وصف"), ("en[title]", "Title " + prefix), ("en[desc]", "Desc"), ("en[slug]", prefix + "-slug")],
            image ? ["ar[image]", "en[image]"] : []);

    private static long Id((HttpStatusCode Status, JsonNode Body) response) => response.Body["data"]!["id"]!.GetValue<long>();

    private static JsonObject Block(JsonNode? ordering) => new()
    {
        ["ordering"] = ordering,
        ["ar"] = new JsonObject { ["title"] = "ع", ["desc"] = "د" },
        ["en"] = new JsonObject { ["title"] = "T", ["desc"] = "D" },
    };
}
