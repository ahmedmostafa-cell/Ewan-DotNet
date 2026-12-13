using System.Net;
using System.Text.Json.Nodes;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Countries;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Categories;

/// <summary>S-022 behaviour on the seeded new schema: dashboard lists/tree/root/features, writes, app lookups, permissions.</summary>
[Trait("Category", "S022")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class CategoryEndpointTests(CountriesApiFixture api) : IClassFixture<CountriesApiFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<string> Admin() => api.TokenForAsync(u => u.Email == "superadmin@ewan.test");

    private async Task<long> IdOfAsync(string englishName)
    {
        await using var db = api.CreateContext();
        return await db.Categories.Where(c => c.Translations.Any(t => t.Locale == "en" && t.Name == englishName)).Select(c => c.Id).SingleAsync(Ct);
    }

    [Fact]
    public async Task Dashboard_index_lists_roots_or_children_and_keeps_the_keyword_in_its_level()
    {
        var token = await Admin();
        var women = await IdOfAsync("Women's Clothing");

        var roots = await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/category", token);
        roots.Body["message"].Should().BeNull("this controller answers message null");
        roots.Body["data"]!.AsArray().Should().OnlyContain(c => c!["parent"] == null);
        var children = await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/category?category_id={women}", token);
        children.Body["data"]!.AsArray().Select(c => c!["label"]!.GetValue<string>()).Should().BeEquivalentTo(["Dresses", "Abayas"]);
        children.Body["data"]![0]!["parent"]!["id"]!.GetValue<long>().Should().Be(women);
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/category?category_id=x", token)).Body["data"]!.AsArray().Should().BeEmpty();
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/category?keyword=Dress", token)).Body["data"]!.AsArray().Should().BeEmpty("(roots AND name) — Dresses is not a root");

        await using (var db = api.CreateContext())
        {
            var dresses = await db.Categories.Include(c => c.Translations).SingleAsync(c => c.Translations.Any(t => t.Name == "Dresses"), Ct);
            dresses.Translations.Single(t => t.Locale == "en").Desc = "evening wear";
            await db.SaveChangesAsync(Ct);
        }

        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/category?keyword=evening", token)).Body["data"]!.AsArray()
            .Should().BeEmpty("Q-03 (F413): a sub-category's description no longer escapes the main list (Laravel: OR desc LIKE)");
        (await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/category?category_id={women}&keyword=evening", token)).Body["data"]!.AsArray()
            .Select(c => c!["label"]!.GetValue<string>()).Should().Equal(["Dresses"], "a description match inside the level is found");
    }

    [Fact]
    public async Task Show_counts_leaf_products_and_the_tree_root_and_main_lists_follow_laravel()
    {
        var token = await Admin();
        var women = await IdOfAsync("Women's Clothing");
        var dresses = await IdOfAsync("Dresses");

        var shown = (await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/category/{women}", token)).Body["data"]!;
        shown["count_of_children"]!.GetValue<int>().Should().Be(2);
        shown["count_of_products"]!.GetValue<int>().Should().BeGreaterThan(0, "products of the leaf descendants");
        shown["en"]!["label"]!.GetValue<string>().Should().Be("Women's Clothing");
        var simple = (await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/category?category_id={women}", token)).Body["data"]![0]!;
        simple["tag"].Should().BeNull();
        simple["image"]!.GetValue<string>().Should().StartWith("http://ewan.test/");

        (await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/category/{dresses}/get_root", token)).Body["data"]!["id"]!.GetValue<long>().Should().Be(women);
        (await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/category/{women}/get_root", token)).Body["data"]!["id"]!.GetValue<long>().Should().Be(women);
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/category/999999/get_root", token)).Status.Should().Be(HttpStatusCode.NotFound);

        var tree = (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/category_tree", token)).Body["data"]!.AsArray();
        var womenNode = tree.Single(n => n!["id"]!.GetValue<long>() == women)!;
        womenNode["children"]!.AsArray().Should().HaveCount(2);
        womenNode["children"]![0]!.AsObject().ContainsKey("children").Should().BeFalse("children only when there are some");
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/get_all_main_category", token)).Body["data"]!.AsArray().Should().OnlyContain(c => c!["parent"] == null);
        var all = (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/get_all_category", token)).Body["data"]!.AsArray();
        all.Select(c => c!["id"]!.GetValue<long>()).Should().BeInAscendingOrder();
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/category/999999", token)).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Features_bundle_uses_only_the_first_category()
    {
        var token = await Admin();
        var dresses = await IdOfAsync("Dresses");
        var perfumes = await IdOfAsync("Perfumes");

        var clothing = (await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/get_categories_features?category_ids[]={dresses}", token)).Body["data"]!;
        clothing["colors"]!.AsArray().Should().NotBeEmpty();
        clothing["sizes"]!.AsArray().Should().NotBeEmpty();
        clothing["features"]![0]!["categories"]!.AsArray().Should().NotBeEmpty();
        clothing["features"]![0]!["values"]!.AsArray().Should().NotBeEmpty();

        var first = (await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/get_categories_features?category_ids[]={perfumes}&category_ids[]={dresses}", token)).Body["data"]!;
        var lowerFirst = Math.Min(perfumes, dresses) == dresses ? clothing : null;
        if (lowerFirst is null)
        {
            first["sizes"]!.AsArray().Should().BeEmpty("only the first (lower id) category counts and perfumes have no sizes");
        }
        else
        {
            first["sizes"]!.ToJsonString().Should().Be(clothing["sizes"]!.ToJsonString());
        }

        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/get_categories_features", token)).Body["data"]!["features"]!.AsArray().Should().BeEmpty();
    }

    [Fact]
    public async Task Store_update_and_delete_follow_category_request()
    {
        var token = await Admin();
        var women = await IdOfAsync("Women's Clothing");

        var created = await api.SendFormAsync(HttpMethod.Post, "/api/dashboard/category", token,
            [("parent_id", women.ToString(System.Globalization.CultureInfo.InvariantCulture)), ("ordering", "4"), ("ar[name]", "تنانير"), ("en[name]", "Skirts"), ("en[tag]", "summer"), ("en[slug]", "skirts")], "image");
        created.Status.Should().Be(HttpStatusCode.Created);
        created.Body["message"]!.GetValue<string>().Should().Be("added successfully");
        var data = created.Body["data"]!;
        data["parent"]!["id"]!.GetValue<long>().Should().Be(women);
        data["en"]!["tag"]!.GetValue<string>().Should().Be("summer");
        data["image"]!.GetValue<string>().Should().Contain("/storage/images/categories/");
        var id = data["id"]!.GetValue<long>();

        var self = await api.SendJsonAsync(HttpMethod.Patch, $"/api/dashboard/category/{id}", token, new JsonObject { ["parent_id"] = id });
        self.Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        self.Body["message"]!.GetValue<string>().Should().Be("verify the data");
        var colorOnSub = await api.SendJsonAsync(HttpMethod.Patch, $"/api/dashboard/category/{id}", token, new JsonObject { ["have_color"] = 1 });
        colorOnSub.Body["message"]!.GetValue<string>().Should().Be("It is not possible to specify a color or size with a sub category");

        var updated = await api.SendJsonAsync(HttpMethod.Put, $"/api/dashboard/category/{id}", token, new JsonObject
        {
            ["parent_id"] = null,
            ["is_active"] = 0,
            ["provider_add_product"] = "1",
            ["ordering"] = null,
            ["en"] = new JsonObject { ["name"] = null, ["desc"] = "Long skirts", ["tag"] = null },
        });
        updated.Body["message"]!.GetValue<string>().Should().Be("update successfully");
        var after = updated.Body["data"]!;
        after["parent"].Should().BeNull("an explicit null parent makes it a root");
        after["is_active"]!.GetValue<bool>().Should().BeFalse();
        after["provider_add_product"]!.GetValue<bool>().Should().BeTrue();
        after["ordering"].Should().BeNull();
        after["en"]!["label"]!.GetValue<string>().Should().Be("Skirts");
        after["en"]!["desc"]!.GetValue<string>().Should().Be("Long skirts");
        after["en"]!["tag"].Should().BeNull();

        var colored = await api.SendJsonAsync(HttpMethod.Patch, $"/api/dashboard/category/{id}", token, new JsonObject { ["have_color"] = 1, ["have_size"] = "1" });
        colored.Body["data"]!["have_color"]!.GetValue<bool>().Should().BeTrue("a root may have colors and sizes");

        (await api.SendJsonAsync(HttpMethod.Delete, $"/api/dashboard/category/{id}", token)).Body["status"]!.GetValue<string>().Should().Be("success");
        (await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/category/{id}", token)).Status.Should().Be(HttpStatusCode.NotFound);
        await using var db = api.CreateContext();
        (await db.Categories.IgnoreQueryFilters().SingleAsync(c => c.Id == id, Ct)).DeletedAt.Should().NotBeNull("soft-deleted (S-022 FR-004)");
        (await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/category", token, new JsonObject())).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await api.SendJsonAsync(HttpMethod.Patch, "/api/dashboard/category/999999", token, new JsonObject())).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Apps_and_providers_see_their_categories()
    {
        var main = (await api.SendJsonAsync(HttpMethod.Get, "/api/client/main_category")).Body;
        main["message"].Should().BeNull();
        // Other suites add childless roots with a null ordering (they sort first), so look for any root with children.
        main["data"]!.AsArray().Should().Contain(c => c!["sub_categories"]!.AsArray().Count > 0);
        main["data"]![0]!.AsObject().Select(p => p.Key).Should().Equal("id", "name", "image", "sub_categories", "name_ar", "name_en");

        long provider;
        await using (var db = api.CreateContext())
        {
            provider = await db.Users.Where(u => u.AccountType == AccountTypes.Provider).OrderBy(u => u.Id).Select(u => u.Id).FirstAsync(Ct);
        }

        var store = (await api.SendJsonAsync(HttpMethod.Get, $"/api/client/provider_categories/{provider}")).Body["data"]!.AsArray();
        store.Should().NotBeEmpty("the provider's main category's active children");
        (await api.SendJsonAsync(HttpMethod.Get, "/api/client/provider_categories/1")).Status.Should().Be(HttpStatusCode.NotFound, "user 1 is staff");

        var guest = (await api.SendJsonAsync(HttpMethod.Get, "/api/provider/categories")).Body["data"]!.AsArray();
        guest.Should().OnlyContain(c => c!["sub_categories"]!.AsArray().Count > 0);
        var parentId = guest[0]!["id"]!.GetValue<long>();
        (await api.SendJsonAsync(HttpMethod.Get, $"/api/provider/categories/{parentId}")).Body["data"]!.AsArray().Should().NotBeEmpty();

        var token = await api.TokenForAsync(u => u.Id == provider);
        var mine = (await api.SendJsonAsync(HttpMethod.Get, "/api/provider/categories", token)).Body["data"]!.AsArray();
        mine.Should().ContainSingle("one main category");
        var subs = mine[0]!["sub_categories"]!.AsArray();
        subs.Should().HaveCount(2, "only the provider's sub-categories");
        var available = (await api.SendJsonAsync(HttpMethod.Get, "/api/provider/provider/categories", token)).Body["data"]!.AsArray();
        available[0]!["sub_categories"]!.AsArray().Should().HaveCount(2);
        var mainId = mine[0]!["id"]!.GetValue<long>();
        (await api.SendJsonAsync(HttpMethod.Get, $"/api/provider/provider/categories/{mainId}", token)).Body["data"]!.AsArray().Should().HaveCount(2);
        (await api.SendJsonAsync(HttpMethod.Get, "/api/provider/provider/categories")).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await api.SendJsonAsync(HttpMethod.Get, $"/api/provider/provider/categories/{mainId}")).Status.Should().Be(HttpStatusCode.Unauthorized);

        var clients = (await api.SendJsonAsync(HttpMethod.Get, "/api/provider/provider_clients", token)).Body["data"]!.AsArray();
        clients.Should().NotBeEmpty();
        clients[0]!["number_of_orders"]!.GetValue<int>().Should().BeGreaterThan(0);
        clients[0]!["country"]!["id"]!.GetValue<long>().Should().BePositive();
        clients[0]!["avatar"]!.GetValue<string>().Should().StartWith("http://ewan.test/");
        (await api.SendJsonAsync(HttpMethod.Get, "/api/provider/provider_clients")).Body["data"]!.AsArray().Should().BeEmpty("a guest has no clients");
    }

    [Fact]
    public async Task Edge_cases_inactive_roots_unlinked_providers_bad_ids_and_image_replacement()
    {
        var token = await Admin();
        var hidden = await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/category", token, new JsonObject
        {
            ["is_active"] = 0,
            ["ar"] = new JsonObject { ["name"] = "مخفي" },
            ["en"] = new JsonObject { ["name"] = "Hidden" },
        });
        var hiddenId = hidden.Body["data"]!["id"]!.GetValue<long>();
        (await api.SendJsonAsync(HttpMethod.Get, "/api/client/main_category")).Body["data"]!.AsArray().Should().NotContain(c => c!["id"]!.GetValue<long>() == hiddenId);
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/category?keyword=Hidd", token)).Body["data"]!.AsArray()
            .Select(c => c!["id"]!.GetValue<long>()).Should().Contain(hiddenId, "a root matching by name");

        long lonely;
        await using (var db = api.CreateContext())
        {
            var user = new User { AccountType = AccountTypes.Provider, FullName = "No Categories", PhoneCode = "966", Phone = "596000001" };
            db.Users.Add(user);
            await db.SaveChangesAsync(Ct);
            lonely = user.Id;
        }

        (await api.SendJsonAsync(HttpMethod.Get, $"/api/client/provider_categories/{lonely}")).Body["data"]!.AsArray().Should().BeEmpty();
        (await api.SendJsonAsync(HttpMethod.Get, "/api/provider/categories/x")).Body["data"]!.AsArray().Should().BeEmpty();
        (await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/category", token, new JsonObject
        {
            ["parent_id"] = "x",
            ["ar"] = new JsonObject { ["name"] = "س" },
            ["en"] = new JsonObject { ["name"] = "Xx" },
        })).Body["errors"]!.AsObject().Select(e => e.Key).Should().Contain("parent_id");

        var first = await api.SendFormAsync(HttpMethod.Post, "/api/dashboard/category", token, [("ar[name]", "صور"), ("en[name]", "Images")], "image");
        var id = first.Body["data"]!["id"]!.GetValue<long>();
        var oldFile = api.StoredPath(first.Body["data"]!["image"]!.GetValue<string>());
        var replaced = await api.SendFormAsync(HttpMethod.Post, $"/api/dashboard/category/{id}", token, [("_method", "PATCH")], "image");
        var newFile = api.StoredPath(replaced.Body["data"]!["image"]!.GetValue<string>());
        File.Exists(newFile).Should().BeTrue();
        File.Exists(oldFile).Should().Be(newFile == oldFile, "the replaced image is deleted");
    }

    /// <summary>
    /// G-05 decision 1 (D14): a store's <c>categories</c> page when <c>page</c> is sent (15 main categories a page, Laravel's
    /// <c>links</c> and <c>meta</c>); without it, and for a guest, the answer is unchanged.
    /// </summary>
    [Fact]
    [Trait("Category", "G05")]
    public async Task G05_D14_a_store_gets_its_main_categories_fifteen_a_page_when_it_asks()
    {
        long provider;
        List<long> mains;
        await using (var db = api.CreateContext())
        {
            var user = new User { AccountType = AccountTypes.Provider, FullName = "Paged Categories", PhoneCode = "966", Phone = "596000016" };
            db.Users.Add(user);
            var roots = Enumerable.Range(1, 16).Select(i => new Category
            {
                CreatedAt = DateTime.UtcNow,
                Translations = { new CategoryTranslation { Locale = "en", Name = "Paged " + i }, new CategoryTranslation { Locale = "ar", Name = "صفحة " + i } },
            }).ToList();
            db.Categories.AddRange(roots);
            await db.SaveChangesAsync(Ct);
            db.ProviderCategories.AddRange(roots.Select(c => new ProviderCategory { ProviderUserId = user.Id, CategoryId = c.Id }));
            await db.SaveChangesAsync(Ct);
            (provider, mains) = (user.Id, roots.Select(c => c.Id).ToList());
        }

        var token = await api.TokenForAsync(u => u.Id == provider);
        static string[] Keys(JsonNode body) => body.AsObject().Select(p => p.Key).ToArray();
        static long[] Ids(JsonNode body) => body["data"]!.AsArray().Select(c => c!["id"]!.GetValue<long>()).ToArray();

        var all = (await api.SendJsonAsync(HttpMethod.Get, "/api/provider/categories", token)).Body;
        Keys(all).Should().Equal("data", "status", "message");
        Ids(all).Should().Equal(mains, "without page every main category, as before");

        var first = (await api.SendJsonAsync(HttpMethod.Get, "/api/provider/categories?page=1", token)).Body;
        Keys(first).Should().Equal("data", "links", "meta", "status", "message");
        Ids(first).Should().Equal(mains.Take(15));
        (first["meta"]!["total"]!.GetValue<long>(), first["meta"]!["last_page"]!.GetValue<long>(), first["meta"]!["per_page"]!.GetValue<long>(), first["message"])
            .Should().Be((16L, 2L, 15L, (JsonNode?)null));
        first["data"]![0]!.AsObject().Select(p => p.Key).Should().Equal(all["data"]![0]!.AsObject().Select(p => p.Key), "the same item resource");
        var second = (await api.SendJsonAsync(HttpMethod.Get, "/api/provider/categories?page=2", token)).Body;
        Ids(second).Should().Equal(mains.Skip(15));
        (second["meta"]!["current_page"]!.GetValue<long>(), second["links"]!["next"]).Should().Be((2L, (JsonNode?)null));

        var guest = (await api.SendJsonAsync(HttpMethod.Get, "/api/provider/categories?page=1")).Body;
        Keys(guest).Should().Equal("data", "status", "message");
    }

    // F-04 decision 5: the read-only lookup lists (pickers, filters) are staff routes, tested in VendorStatementTests.
    [Theory]
    [InlineData("GET", "/api/dashboard/category")]
    [InlineData("POST", "/api/dashboard/category")]
    [InlineData("GET", "/api/dashboard/category/1")]
    [InlineData("PUT", "/api/dashboard/category/1")]
    [InlineData("DELETE", "/api/dashboard/category/1")]
    [InlineData("GET", "/api/dashboard/get_all_main_category")]
    [InlineData("GET", "/api/dashboard/get_all_category")]
    [InlineData("GET", "/api/dashboard/get_categories_features")]
    [InlineData("GET", "/api/dashboard/category/1/get_root")]
    public async Task Dashboard_routes_need_staff_with_the_category_permission(string method, string path)
    {
        (await api.SendJsonAsync(new HttpMethod(method), path)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await api.SendJsonAsync(new HttpMethod(method), path, await api.TokenForAsync(u => u.Email == "accountant@ewan.test"))).Status.Should().Be(HttpStatusCode.Forbidden);
        (await api.SendJsonAsync(new HttpMethod(method), path, await api.TokenForAsync(u => u.AccountType == AccountTypes.Client))).Status.Should().Be(HttpStatusCode.Unauthorized, "Q-05 (F305): an account the dashboard does not serve is told it is signed out");
    }
}
