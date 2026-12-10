using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Ewan.Application.Features.Sliders;
using Ewan.Application.Storage;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Countries;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Ewan.IntegrationTests.Sliders;

/// <summary>S-021: the dashboard sliders (v1 CRUD, V2 store/update with the verified-products check), images and permissions.</summary>
[Trait("Category", "S021")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class SliderEndpointTests(CountriesApiFixture api) : IClassFixture<CountriesApiFixture>
{
    private const string S = "/api/dashboard/slider";
    private const string V2 = "/api/v2/dashboard/slider";
    private static int _ordering = 500;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Next() => Interlocked.Increment(ref _ordering).ToString(CultureInfo.InvariantCulture);

    private Task<string> Admin() => api.TokenForAsync(u => u.Email == "superadmin@ewan.test");

    private static long Id((HttpStatusCode Status, JsonNode Body) response) => response.Body["data"]!["id"]!.GetValue<long>();

    private async Task<(long Category, long Provider, long Verified, long Pending)> RefsAsync()
    {
        await using var db = api.CreateContext();
        var category = await db.Categories.OrderBy(c => c.Id).Select(c => c.Id).FirstAsync(Ct);
        var provider = await db.Users.Where(u => u.AccountType == AccountTypes.Provider).OrderBy(u => u.Id).Select(u => u.Id).FirstAsync(Ct);
        var verified = await db.Products.Where(p => p.VerificationStatus == "verified").OrderBy(p => p.Id).Select(p => p.Id).FirstAsync(Ct);
        var pending = await db.Products.Where(p => p.VerificationStatus == "pending").OrderBy(p => p.Id).Select(p => p.Id).FirstOrDefaultAsync(Ct);
        if (pending == 0)
        {
            var product = await db.Products.Where(p => p.Id != verified).OrderBy(p => p.Id).FirstAsync(Ct);
            product.VerificationStatus = "pending";
            await db.SaveChangesAsync(Ct);
            pending = product.Id;
        }

        return (category, provider, verified, pending);
    }

    private Task<(HttpStatusCode Status, JsonNode Body)> StoreAsync(string token, string path, params (string, string)[] fields) =>
        api.SendFormAsync(HttpMethod.Post, path, token,
            [("ar[name]", "بانر"), ("en[name]", "Banner"), ("en[slug]", "banner-" + Next()), ("ordering", Next()), .. fields], "ar[image]", "en[image]");

    [Fact]
    public async Task Store_answers_the_created_model_and_lists_it_newest_first()
    {
        var token = await Admin();
        var refs = await RefsAsync();

        var created = await StoreAsync(token, S, ("type", "provider"), ("provider_id", refs.Provider.ToString(CultureInfo.InvariantCulture)), ("en[desc]", "Deals"));

        created.Status.Should().Be(HttpStatusCode.Created, created.Body.ToJsonString());
        var data = created.Body["data"]!;
        (created.Body["message"]!.GetValue<string>(), data["type"]!.GetValue<string>(), data["is_active"]!.GetValue<bool>())
            .Should().Be(("added successfully", "provider", false), "the in-memory model has no is_active unless one was sent");
        data["images"]!.AsObject().Select(p => p.Key).Should().Equal("ar", "en");
        data["image"]!.GetValue<string>().Should().Be(data["images"]!["en"]!.GetValue<string>());
        File.Exists(api.StoredPath(data["image"]!.GetValue<string>())).Should().BeTrue();
        (data["product_ids"], data["products"]!.ToJsonString(), data["category_id"]).Should().Be((null, "[]", null));
        data["provider"]!["id"]!.GetValue<long>().Should().Be(refs.Provider);
        (data["en"]!["name"]!.GetValue<string>(), data["en"]!["desc"]!.GetValue<string>()).Should().Be(("Banner", "Deals"));

        var shown = await api.SendJsonAsync(HttpMethod.Get, $"{S}/{Id(created)}", token);
        shown.Body["data"]!["is_active"]!.GetValue<bool>().Should().BeTrue("the column defaults to active");
        var list = await api.SendJsonAsync(HttpMethod.Get, S, token);
        var first = list.Body["data"]![0]!;
        (first["id"]!.GetValue<long>(), first["name"]!.GetValue<string>()).Should().Be((Id(created), "Banner"));
        first["slug"]!.GetValue<string>().Should().StartWith("banner-");
        list.Body["meta"]!["per_page"]!.GetValue<int>().Should().Be(15);

        var arabic = await api.SendJsonAsync(HttpMethod.Get, S, token, locale: "ar");
        arabic.Body["data"]![0]!["name"]!.GetValue<string>().Should().Be("بانر");
    }

    [Fact]
    public async Task Category_sliders_keep_product_ids_as_sent_and_render_the_live_products()
    {
        var token = await Admin();
        var refs = await RefsAsync();

        var created = await StoreAsync(token, S, ("type", "category"), ("category_id", refs.Category.ToString(CultureInfo.InvariantCulture)), ("is_active", "1"),
            ("product_ids[0]", refs.Verified.ToString(CultureInfo.InvariantCulture)), ("product_ids[1]", "999999"));

        created.Status.Should().Be(HttpStatusCode.Created, created.Body.ToJsonString());
        var data = created.Body["data"]!;
        data["product_ids"]!.ToJsonString().Should().Be($"[\"{refs.Verified}\",\"999999\"]", "the json cast prints the form's strings back");
        data["products"]!.AsArray().Select(p => p!["id"]!.GetValue<long>()).Should().Equal(refs.Verified);
        data["products"]![0]!.AsObject().ContainsKey("verification_status").Should().BeTrue("SimpleProductResource");
        (data["is_active"]!.GetValue<bool>(), data["category_id"]!["id"]!.GetValue<long>(), data["provider"]).Should().Be((true, refs.Category, null));

        var json = await api.SendJsonAsync(HttpMethod.Put, $"{S}/{Id(created)}", token, new JsonObject
        {
            ["type"] = "category",
            ["category_id"] = refs.Category,
            ["product_ids"] = new JsonArray(refs.Verified),
            ["ordering"] = null,
        });
        json.Status.Should().Be(HttpStatusCode.OK, json.Body.ToJsonString());
        (json.Body["data"]!["product_ids"]!.ToJsonString(), json.Body["data"]!["ordering"]!.GetValue<int>()).Should().Be(($"[{refs.Verified}]", 0));

        var scalar = await api.SendJsonAsync(HttpMethod.Put, $"{S}/{Id(created)}", token, new JsonObject
        {
            ["type"] = "category",
            ["category_id"] = refs.Category,
            ["product_ids"] = refs.Verified.ToString(CultureInfo.InvariantCulture),
        });
        scalar.Body["data"]!["products"]!.AsArray().Should().ContainSingle("a scalar is one id");
    }

    [Fact]
    public async Task Validation_follows_slider_request()
    {
        var token = await Admin();
        var refs = await RefsAsync();

        var empty = await api.SendJsonAsync(HttpMethod.Post, S, token, new JsonObject());
        empty.Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        empty.Body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("ordering", "type", "ar.name", "ar.image", "en.name", "en.image");

        var category = await api.SendJsonAsync(HttpMethod.Post, S, token, new JsonObject { ["type"] = "category", ["ordering"] = 1, ["is_active"] = 3, ["provider_id"] = 999999 });
        category.Body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("ordering", "is_active", "category_id", "product_ids", "provider_id", "ar.name", "ar.image", "en.name", "en.image");

        long deleted;
        await using (var db = api.CreateContext())
        {
            var user = await db.Users.Where(u => u.AccountType == AccountTypes.Client).OrderByDescending(u => u.Id).FirstAsync(Ct);
            user.DeletedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(Ct);
            deleted = user.Id;
        }

        var stored = await StoreAsync(token, S, ("type", "provider"), ("provider_id", deleted.ToString(CultureInfo.InvariantCulture)));
        stored.Status.Should().Be(HttpStatusCode.Created, "exists:users,id reads the raw table");
        stored.Body["data"]!["provider"].Should().BeNull("the user relation skips soft-deleted accounts");

        var notInteger = await StoreAsync(token, S, ("type", "category"), ("category_id", refs.Category.ToString(CultureInfo.InvariantCulture)), ("product_ids[0]", "1"));
        notInteger.Status.Should().Be(HttpStatusCode.Created);
        var word = await api.SendJsonAsync(HttpMethod.Put, $"{S}/{Id(notInteger)}", token, new JsonObject { ["type"] = "provider", ["provider_id"] = refs.Provider, ["ordering"] = "abc" });
        word.Status.Should().Be(HttpStatusCode.UnprocessableEntity, "MySQL refuses the integer column inside Laravel's try");
        word.Body["messages"]!.GetValue<string>().Should().Be("The data was not saved, please try again", "Q-03 (F403): Laravel's en dashboard file kept the Arabic text");
    }

    [Fact]
    public async Task Update_switches_the_target_keeps_its_own_ordering_and_replaces_images()
    {
        var token = await Admin();
        var refs = await RefsAsync();
        var created = await StoreAsync(token, S, ("type", "category"), ("category_id", refs.Category.ToString(CultureInfo.InvariantCulture)), ("product_ids[0]", refs.Verified.ToString(CultureInfo.InvariantCulture)));
        var id = Id(created);
        var oldImage = created.Body["data"]!["images"]!["ar"]!.GetValue<string>();
        var ordering = created.Body["data"]!["ordering"]!.GetValue<int>();

        var provider = await api.SendJsonAsync(HttpMethod.Patch, $"{S}/{id}", token, new JsonObject
        {
            ["type"] = "provider",
            ["provider_id"] = refs.Provider,
            ["ordering"] = ordering,
            ["is_active"] = 0,
            ["en"] = new JsonObject { ["name"] = null, ["desc"] = null, ["slug"] = null },
        });
        provider.Status.Should().Be(HttpStatusCode.OK, provider.Body.ToJsonString());
        var data = provider.Body["data"]!;
        (provider.Body["message"]!.GetValue<string>(), data["product_ids"], data["is_active"]!.GetValue<bool>(), data["en"]!["name"]).Should()
            .Be(("update successfully", null, false, null), "a provider slider drops its products; its own ordering is not taken");
        data["category_id"]!["id"]!.GetValue<long>().Should().Be(refs.Category, "update clears only the other target's ids");

        var back = await api.SendJsonAsync(HttpMethod.Put, $"{S}/{id}", token, new JsonObject
        {
            ["type"] = "category",
            ["category_id"] = null,
            ["provider_id"] = null,
            ["product_ids"] = null,
        });
        back.Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        back.Body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("category_id", "product_ids");
        var cleared = await api.SendJsonAsync(HttpMethod.Put, $"{S}/{id}", token, new JsonObject
        {
            ["type"] = "category",
            ["category_id"] = refs.Category,
            ["product_ids"] = new JsonArray(refs.Verified),
            ["provider_id"] = null,
        });
        cleared.Body["data"]!["provider"].Should().BeNull();

        var keyed = await api.SendJsonAsync(HttpMethod.Put, $"{S}/{id}", token, new JsonObject
        {
            ["type"] = "category",
            ["category_id"] = refs.Category,
            ["product_ids"] = new JsonObject { ["a"] = refs.Verified, ["b"] = 1.5, ["c"] = true, ["d"] = null },
        });
        keyed.Body["data"]!["product_ids"]!.ToJsonString().Should().Be($"{{\"a\":{refs.Verified},\"b\":1.5,\"c\":true,\"d\":null}}", "the json cast prints an object back");
        keyed.Body["data"]!["products"]!.AsArray().Select(p => p!["id"]!.GetValue<long>()).Should().Contain(refs.Verified);
        var nullCategory = await api.SendJsonAsync(HttpMethod.Put, $"{S}/{id}", token, new JsonObject
        {
            ["type"] = "provider",
            ["provider_id"] = refs.Provider,
            ["category_id"] = null,
        });
        nullCategory.Body["errors"]!.AsObject().Select(e => e.Key).Should().Equal(["category_id"], "exists runs on a present null (no nullable rule)");
        var nullProducts = await api.SendJsonAsync(HttpMethod.Put, $"{S}/{id}", token, new JsonObject
        {
            ["type"] = "provider",
            ["provider_id"] = refs.Provider,
            ["product_ids"] = null,
        });
        nullProducts.Body["data"]!["product_ids"].Should().BeNull();

        var replaced = await api.SendFormAsync(HttpMethod.Post, $"{S}/{id}", token, [("_method", "PUT"), ("type", "category"), ("category_id", refs.Category.ToString(CultureInfo.InvariantCulture)), ("product_ids[0]", "1")], "ar[image]");
        replaced.Status.Should().Be(HttpStatusCode.OK, replaced.Body.ToJsonString());
        var newImage = replaced.Body["data"]!["images"]!["ar"]!.GetValue<string>();
        newImage.Should().NotBe(oldImage);
        (File.Exists(api.StoredPath(oldImage)), File.Exists(api.StoredPath(newImage))).Should().Be((false, true));

        (await api.SendJsonAsync(HttpMethod.Put, $"{S}/999999", token, new JsonObject { ["type"] = "provider", ["provider_id"] = refs.Provider })).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendJsonAsync(HttpMethod.Put, $"{S}/abc", token, new JsonObject { ["type"] = "provider", ["provider_id"] = refs.Provider })).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendJsonAsync(HttpMethod.Get, $"{S}/999999", token)).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task V2_refuses_products_that_are_not_verified_and_updates_with_the_store_rules()
    {
        var token = await Admin();
        var refs = await RefsAsync();
        int count;
        await using (var db = api.CreateContext())
        {
            count = await db.Sliders.CountAsync(Ct);
        }

        var refused = await StoreAsync(token, V2, ("type", "category"), ("category_id", refs.Category.ToString(CultureInfo.InvariantCulture)),
            ("product_ids[0]", refs.Verified.ToString(CultureInfo.InvariantCulture)), ("product_ids[1]", refs.Pending.ToString(CultureInfo.InvariantCulture)));
        refused.Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        refused.Body.ToJsonString().Should().Be("""{"status":"fail","data":null,"messages":"There are products that are not verified"}""");
        await using (var db = api.CreateContext())
        {
            (await db.Sliders.CountAsync(Ct)).Should().Be(count);
        }

        var provider = await StoreAsync(token, V2, ("type", "provider"), ("provider_id", refs.Provider.ToString(CultureInfo.InvariantCulture)));
        provider.Status.Should().Be(HttpStatusCode.Created, "decision 3: no product ids, no check (Laravel's whereIn(null) was a 500)");
        var verified = await StoreAsync(token, V2, ("type", "category"), ("category_id", refs.Category.ToString(CultureInfo.InvariantCulture)), ("product_ids[0]", refs.Verified.ToString(CultureInfo.InvariantCulture)));
        verified.Status.Should().Be(HttpStatusCode.Created);

        var id = Id(verified);
        var own = verified.Body["data"]!["ordering"]!.GetValue<int>().ToString(CultureInfo.InvariantCulture);
        var sameOrdering = await api.SendFormAsync(HttpMethod.Post, $"{V2}/{id}", token,
            [("_method", "PUT"), ("ar[name]", "ب"), ("en[name]", "B"), ("ordering", own), ("type", "provider"), ("provider_id", refs.Provider.ToString(CultureInfo.InvariantCulture))], "ar[image]", "en[image]");
        sameOrdering.Status.Should().Be(HttpStatusCode.UnprocessableEntity, "V2's id route parameter hides the slider from SliderRequest: its own ordering counts as taken");
        sameOrdering.Body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("ordering");

        var pending = await api.SendFormAsync(HttpMethod.Post, $"{V2}/{id}", token,
            [("_method", "PUT"), ("ar[name]", "ب"), ("en[name]", "B"), ("ordering", Next()), ("type", "category"), ("category_id", refs.Category.ToString(CultureInfo.InvariantCulture)), ("product_ids[0]", refs.Pending.ToString(CultureInfo.InvariantCulture))], "ar[image]", "en[image]");
        pending.Body["messages"]!.GetValue<string>().Should().Be("There are products that are not verified");
        var moved = await api.SendFormAsync(HttpMethod.Post, $"{V2}/{id}", token,
            [("_method", "PUT"), ("ar[name]", "ب"), ("en[name]", "B"), ("ordering", Next()), ("type", "provider"), ("provider_id", refs.Provider.ToString(CultureInfo.InvariantCulture))], "ar[image]", "en[image]");
        moved.Status.Should().Be(HttpStatusCode.OK, moved.Body.ToJsonString());
        moved.Body["data"]!["product_ids"].Should().BeNull();
        (await api.SendFormAsync(HttpMethod.Post, $"{V2}/999999", token,
            [("_method", "PUT"), ("ar[name]", "ب"), ("en[name]", "B"), ("ordering", Next()), ("type", "provider"), ("provider_id", refs.Provider.ToString(CultureInfo.InvariantCulture))], "ar[image]", "en[image]")).Status
            .Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Keyword_searches_any_locales_name_slug_or_desc()
    {
        var token = await Admin();
        var refs = await RefsAsync();
        var mark = "kw" + Next();
        var byName = await StoreAsync(token, S, ("type", "provider"), ("provider_id", refs.Provider.ToString(CultureInfo.InvariantCulture)), ("ar[name]", "اسم " + mark));
        var bySlug = await StoreAsync(token, S, ("type", "provider"), ("provider_id", refs.Provider.ToString(CultureInfo.InvariantCulture)), ("ar[slug]", mark + "-slug"));
        var byDesc = await StoreAsync(token, S, ("type", "provider"), ("provider_id", refs.Provider.ToString(CultureInfo.InvariantCulture)), ("en[desc]", "about " + mark));

        var found = await api.SendJsonAsync(HttpMethod.Get, $"{S}?keyword={mark}", token);
        found.Body["data"]!.AsArray().Select(s => s!["id"]!.GetValue<long>()).Should().Equal(Id(byDesc), Id(bySlug), Id(byName));
        var all = await api.SendJsonAsync(HttpMethod.Get, $"{S}?keyword=0", token);
        all.Body["meta"]!["total"]!.GetValue<long>().Should().BeGreaterThan(3, "a falsy keyword is no filter");
    }

    [Fact]
    public async Task Destroy_removes_the_slider_and_its_images()
    {
        var token = await Admin();
        var refs = await RefsAsync();
        var created = await StoreAsync(token, S, ("type", "provider"), ("provider_id", refs.Provider.ToString(CultureInfo.InvariantCulture)));
        var image = created.Body["data"]!["image"]!.GetValue<string>();

        var deleted = await api.SendJsonAsync(HttpMethod.Delete, $"{S}/{Id(created)}", token);

        deleted.Body.ToJsonString().Should().Be("""{"status":"success","data":null,"messages":"deleted successfully"}""");
        File.Exists(api.StoredPath(image)).Should().BeFalse();
        (await api.SendJsonAsync(HttpMethod.Delete, $"{S}/{Id(created)}", token)).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Failed_image_deletes_are_logged_and_the_slider_is_still_removed()
    {
        foreach (var enabled in new[] { true, false })
        {
            var token = await Admin();
            var refs = await RefsAsync();
            var created = await StoreAsync(token, S, ("type", "provider"), ("provider_id", refs.Provider.ToString(CultureInfo.InvariantCulture)));
            using var scope = api.Factory.Services.CreateScope();
            var logger = new CountingLogger(enabled);
            await using var db = api.CreateContext();
            var handlers = new DashboardSliderHandlers(db, scope.ServiceProvider.GetRequiredService<LaravelUploads>(),
                new UndeletableDisk(scope.ServiceProvider.GetRequiredService<IPublicDisk>()), logger);

            await handlers.Handle(new DeleteDashboardSlider(Id(created).ToString(CultureInfo.InvariantCulture)), Ct);

            (await db.Sliders.AnyAsync(s => s.Id == Id(created), Ct)).Should().BeFalse();
            logger.Warnings.Should().Be(enabled ? 2 : 0);
        }
    }

    [Theory]
    [InlineData("GET", S)]
    [InlineData("POST", S)]
    [InlineData("GET", S + "/1")]
    [InlineData("PUT", S + "/1")]
    [InlineData("PATCH", S + "/1")]
    [InlineData("DELETE", S + "/1")]
    [InlineData("POST", V2)]
    [InlineData("PUT", V2 + "/1")]
    public async Task Slider_routes_need_staff_with_the_slider_permission(string method, string path)
    {
        (await api.SendJsonAsync(new HttpMethod(method), path)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await api.SendJsonAsync(new HttpMethod(method), path, await api.TokenForAsync(u => u.Email == "accountant@ewan.test"))).Status.Should().Be(HttpStatusCode.Forbidden);
        (await api.SendJsonAsync(new HttpMethod(method), path, await api.TokenForAsync(u => u.AccountType == AccountTypes.Client))).Status.Should().Be(HttpStatusCode.Unauthorized, "Q-05 (F305): an account the dashboard does not serve is told it is signed out");
    }

    private sealed class UndeletableDisk(IPublicDisk inner) : IPublicDisk
    {
        public void Put(string path, byte[] contents) => inner.Put(path, contents);

        public bool Exists(string path) => inner.Exists(path);

        public byte[]? Read(string path) => inner.Read(path);

        public bool Delete(string path) => throw new IOException("locked");

        public string Url(string path, string requestRoot) => inner.Url(path, requestRoot);
    }

    private sealed class CountingLogger(bool enabled) : ILogger<DashboardSliderHandlers>
    {
        public int Warnings { get; private set; }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => enabled;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Warnings += logLevel == LogLevel.Warning ? 1 : 0;
    }
}
