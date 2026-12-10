using System.Net;
using System.Text.Json.Nodes;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Countries;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.ColorsSizes;

/// <summary>S-023 behaviour: colors and sizes — lists, uniqueness scopes, images, category links, in-use deletes, permissions.</summary>
[Trait("Category", "S023")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class ColorSizeEndpointTests(CountriesApiFixture api) : IClassFixture<CountriesApiFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<string> Admin() => api.TokenForAsync(u => u.Email == "superadmin@ewan.test");

    [Fact]
    public async Task Colors_list_search_and_show()
    {
        var token = await Admin();
        var page = await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/color", token);
        page.Body["meta"]!["per_page"]!.GetValue<int>().Should().Be(15);
        var first = page.Body["data"]![0]!;
        first.AsObject().Select(p => p.Key).Should().Equal("id", "name", "hex", "image", "ordering");
        first["image"]!.GetValue<string>().Should().BeEmpty("(string) of a missing image");
        var name = first["name"]!.GetValue<string>();
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/color?keyword=" + Uri.EscapeDataString(name[..3]), token)).Body["data"]!.AsArray().Should().NotBeEmpty();
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/colors_without_pagination", token)).Body["data"]!.AsArray().Should().NotBeEmpty();
        var shown = (await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/color/{first["id"]}", token)).Body["data"]!;
        shown["en"]!["name"]!.GetValue<string>().Should().NotBeEmpty();
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/color/999999", token)).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Color_writes_follow_color_request()
    {
        var token = await Admin();
        (await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/color", token, Names("Ink", "حبر"))).Body["errors"]!.AsObject()
            .Select(e => e.Key).Should().Equal("image");
        var created = await api.SendFormAsync(HttpMethod.Post, "/api/dashboard/color", token, [("ordering", "70"), ("ar[name]", "رصاصي"), ("en[name]", "Slate")], "image");
        created.Status.Should().Be(HttpStatusCode.Created);
        var data = created.Body["data"]!;
        data["image"]!.GetValue<string>().Should().Contain("/storage/images/colors/");
        var id = data["id"]!.GetValue<long>();

        var withHex = new JsonObject { ["hex"] = "#ABCDEF" };
        withHex["ar"] = new JsonObject { ["name"] = "سماوي" };
        withHex["en"] = new JsonObject { ["name"] = "Sky" };
        var sky = await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/color", token, withHex);
        sky.Status.Should().Be(HttpStatusCode.Created, "a hex replaces the image");
        var odd = await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/color", token, new JsonObject
        {
            ["hex"] = "#0F0F0F",
            ["ordering"] = "abc",
            ["ar"] = new JsonObject { ["name"] = "غريب" },
            ["en"] = new JsonObject { ["name"] = "Odd" },
        });
        odd.Body["data"]!["ordering"]!.GetValue<int>().Should().Be(0, "MySQL reads a non-number as 0; 0 (Laravel's NULL) never clashes");

        var clash = await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/color", token, new JsonObject
        {
            ["hex"] = "#abcdef",
            ["ordering"] = 70,
            ["ar"] = new JsonObject { ["name"] = "رصاصي" },
            ["en"] = new JsonObject { ["name"] = "Other" },
        });
        clash.Body["errors"]!.AsObject().Select(e => e.Key).Should().Equal(["hex", "ordering", "ar.name"], "hex is case-insensitive; the Arabic name clashes with another color's Arabic name");

        var updated = await api.SendJsonAsync(HttpMethod.Patch, $"/api/dashboard/color/{id}", token, new JsonObject { ["ordering"] = 70, ["en"] = new JsonObject { ["name"] = "Slate" } });
        updated.Status.Should().Be(HttpStatusCode.OK, "its own ordering and names do not clash");
        var oldImage = api.StoredPath(data["image"]!.GetValue<string>());
        var replaced = await api.SendFormAsync(HttpMethod.Post, $"/api/dashboard/color/{id}", token, [("_method", "PATCH"), ("hex", "#010101")], "image");
        File.Exists(api.StoredPath(replaced.Body["data"]!["image"]!.GetValue<string>())).Should().BeTrue();
        replaced.Body["data"]!["hex"]!.GetValue<string>().Should().Be("#010101");
        if (api.StoredPath(replaced.Body["data"]!["image"]!.GetValue<string>()) != oldImage)
        {
            File.Exists(oldImage).Should().BeFalse("the replaced image is deleted");
        }

        var newImage = api.StoredPath(replaced.Body["data"]!["image"]!.GetValue<string>());
        (await api.SendJsonAsync(HttpMethod.Delete, $"/api/dashboard/color/{id}", token)).Body["status"]!.GetValue<string>().Should().Be("success");
        File.Exists(newImage).Should().BeFalse();

        long used;
        await using (var db = api.CreateContext())
        {
            used = await db.Set<ProductVariant>().Where(v => v.ColorId != null).Select(v => v.ColorId!.Value).FirstAsync(Ct);
        }

        (await api.SendJsonAsync(HttpMethod.Delete, $"/api/dashboard/color/{used}", token)).Status.Should().Be(HttpStatusCode.UnprocessableEntity, "in use (FE-6)");
        (await api.SendJsonAsync(HttpMethod.Delete, "/api/dashboard/color/999999", token)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendJsonAsync(HttpMethod.Patch, "/api/dashboard/color/999999", token, new JsonObject())).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Sizes_filter_by_category_and_keep_category_links()
    {
        var token = await Admin();
        long category, other;
        await using (var db = api.CreateContext())
        {
            category = await db.CategorySizes.Select(cs => cs.CategoryId).FirstAsync(Ct);
            other = await db.Categories.Where(c => c.Id != category).Select(c => c.Id).FirstAsync(Ct);
        }

        var filtered = await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/size?category_id={category}", token);
        filtered.Body["data"]!.AsArray().Should().NotBeEmpty().And.OnlyContain(s => s!["categories"]!.AsArray().Any(c => c!["id"]!.GetValue<long>() == category));
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/size?category_id=x", token)).Body["data"]!.AsArray().Should().BeEmpty();
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/size?keyword=zzz", token)).Body["data"]!.AsArray().Should().BeEmpty();
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/sizes_without_pagination", token)).Body["data"]!.AsArray().Should().NotBeEmpty();

        var created = await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/size", token, new JsonObject
        {
            ["category_ids"] = new JsonArray(category, category.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            ["ordering"] = 80,
            ["ar"] = new JsonObject { ["name"] = "عملاق", ["tag"] = "4XL" },
            ["en"] = new JsonObject { ["name"] = "Giant", ["tag"] = "4XL", ["desc"] = "Biggest" },
        });
        created.Body["errors"]!.AsObject().Select(e => e.Key).Should().Equal(["category_ids.0", "category_ids.1"], "distinct (loose PHP comparison)");

        var size = await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/size", token, new JsonObject
        {
            ["category_ids"] = new JsonArray(category),
            ["ordering"] = 80,
            ["ar"] = new JsonObject { ["name"] = "عملاق", ["tag"] = "4XL" },
            ["en"] = new JsonObject { ["name"] = "Giant", ["tag"] = "4XL", ["desc"] = "Biggest" },
        });
        size.Status.Should().Be(HttpStatusCode.Created);
        var id = size.Body["data"]!["id"]!.GetValue<long>();
        size.Body["data"]!["en"]!["desc"]!.GetValue<string>().Should().Be("Biggest");

        var kept = await api.SendJsonAsync(HttpMethod.Patch, $"/api/dashboard/size/{id}", token, new JsonObject { ["en"] = new JsonObject { ["tag"] = "5XL", ["desc"] = null } });
        kept.Body["data"]!["categories"]!.AsArray().Select(c => c!["id"]!.GetValue<long>()).Should().Equal(category);
        kept.Body["data"]!["en"]!["tag"]!.GetValue<string>().Should().Be("5XL");
        kept.Body["data"]!["en"]!["desc"].Should().BeNull();
        var synced = await api.SendJsonAsync(HttpMethod.Put, $"/api/dashboard/size/{id}", token, new JsonObject { ["category_ids"] = new JsonArray(other) });
        synced.Body["data"]!["categories"]!.AsArray().Select(c => c!["id"]!.GetValue<long>()).Should().Equal(other);
        (await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/size/{id}", token)).Body["data"]!["ordering"]!.GetValue<int>().Should().Be(80);
        (await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/size", token, new JsonObject
        {
            ["category_ids"] = new JsonArray(category),
            ["ordering"] = 80,
            ["ar"] = new JsonObject { ["name"] = "x", ["tag"] = "x" },
            ["en"] = new JsonObject { ["name"] = "x", ["tag"] = "x" },
        })).Body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("ordering");

        (await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/size", token, new JsonObject
        {
            ["category_ids"] = new JsonArray(category),
            ["ordering"] = "x",
            ["ar"] = new JsonObject { ["name"] = "ص", ["tag"] = "q" },
            ["en"] = new JsonObject { ["name"] = "Q", ["tag"] = "q" },
        })).Status.Should().Be(HttpStatusCode.Created, "a non-number ordering is 0, which never clashes");
        (await api.SendJsonAsync(HttpMethod.Delete, $"/api/dashboard/size/{id}", token)).Body["status"]!.GetValue<string>().Should().Be("success");
        await using (var db = api.CreateContext())
        {
            (await db.CategorySizes.AnyAsync(cs => cs.SizeId == id, Ct)).Should().BeFalse("links go with the size");
        }

        long used;
        await using (var db = api.CreateContext())
        {
            used = await db.Set<ProductVariant>().Where(v => v.SizeId != null).Select(v => v.SizeId!.Value).FirstAsync(Ct);
        }

        (await api.SendJsonAsync(HttpMethod.Delete, $"/api/dashboard/size/{used}", token)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        await using (var db = api.CreateContext())
        {
            (await db.CategorySizes.AnyAsync(cs => cs.SizeId == used, Ct)).Should().BeTrue("a refused delete keeps the links");
        }

        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/size/999999", token)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendJsonAsync(HttpMethod.Patch, "/api/dashboard/size/999999", token, new JsonObject())).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("GET", "/api/dashboard/color")]
    [InlineData("POST", "/api/dashboard/color")]
    [InlineData("GET", "/api/dashboard/colors_without_pagination")]
    [InlineData("GET", "/api/dashboard/color/1")]
    [InlineData("PUT", "/api/dashboard/color/1")]
    [InlineData("DELETE", "/api/dashboard/color/1")]
    [InlineData("GET", "/api/dashboard/size")]
    [InlineData("POST", "/api/dashboard/size")]
    [InlineData("GET", "/api/dashboard/sizes_without_pagination")]
    [InlineData("GET", "/api/dashboard/size/1")]
    [InlineData("PATCH", "/api/dashboard/size/1")]
    [InlineData("DELETE", "/api/dashboard/size/1")]
    public async Task Routes_need_staff_with_the_permission(string method, string path)
    {
        (await api.SendJsonAsync(new HttpMethod(method), path)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await api.SendJsonAsync(new HttpMethod(method), path, await api.TokenForAsync(u => u.Email == "accountant@ewan.test"))).Status.Should().Be(HttpStatusCode.Forbidden);
        (await api.SendJsonAsync(new HttpMethod(method), path, await api.TokenForAsync(u => u.AccountType == AccountTypes.Client))).Status.Should().Be(HttpStatusCode.Unauthorized, "Q-05 (F305): an account the dashboard does not serve is told it is signed out");
    }

    private static JsonObject Names(string en, string ar) => new() { ["ar"] = new JsonObject { ["name"] = ar }, ["en"] = new JsonObject { ["name"] = en } };
}
