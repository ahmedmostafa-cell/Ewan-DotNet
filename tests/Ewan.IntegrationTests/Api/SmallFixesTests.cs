using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Ewan.Application.Identity;
using Ewan.Domain.Model;
using Ewan.Infrastructure.Seeding;
using Ewan.IntegrationTests.Auth;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Api;

/// <summary>
/// Q-03 small backend fixes: page links keep the filters (QC F107); a positive minimum store wallet saves (F406); a
/// category in use is not deleted (F412); the app's push-token refresh is served (F122); each language answers in its
/// own words (F308, F403, F404, F503); the sub-category search stays in its level (F413); the feature search matches
/// part of a name (F414). Each fact shows the bug case fixed and the legitimate case unchanged.
/// </summary>
[Trait("Category", "Q03")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class SmallFixesTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string Password = "Secret12!";
    private static int _sequence = 300;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Next() => Interlocked.Increment(ref _sequence).ToString("D6", CultureInfo.InvariantCulture);

    private async Task<string> SuperadminTokenAsync()
    {
        var (status, body) = await api.PostAsync("/api/dashboard/login", new JsonObject { ["email"] = "superadmin@ewan.test", ["password"] = SimulationSeeder.DemoPassword });
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        return body["data"]!["token"]!.GetValue<string>();
    }

    private async Task<(User User, string Token)> ClientAsync()
    {
        var phone = "514" + Next();
        await using (var db = api.CreateContext())
        {
            var saudi = await db.Countries.FirstAsync(c => c.PhoneCode == "966", Ct);
            db.Users.Add(new User
            {
                AccountType = AccountTypes.Client,
                FullName = "Q03 " + phone,
                Email = "q03-" + phone + "@ewan.test",
                PhoneCode = "966",
                Phone = phone,
                Password = LaravelPasswordHasher.Hash(Password),
                IsActive = true,
                PhoneVerifiedAt = DateTime.UtcNow,
                CountryId = saudi.Id,
                Locale = "en",
            });
            await db.SaveChangesAsync(Ct);
        }

        await using var read = api.CreateContext();
        var user = await read.Users.SingleAsync(u => u.Phone == phone, Ct);
        var (status, body) = await api.PostAsync("/api/client/login", new JsonObject
        {
            ["phone"] = phone,
            ["password"] = Password,
            ["country_id"] = user.CountryId,
            ["device_token"] = "q03-login-" + phone,
            ["type"] = "android",
        });
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        return (user, body["data"]!["token"]!.GetValue<string>());
    }

    private static Category NewCategory(long? parentId, string name, string? desc = null)
    {
        var category = new Category { ParentId = parentId, ProviderAddProduct = true, Ordering = 900, CreatedAt = DateTime.UtcNow };
        category.Translations.Add(new CategoryTranslation { Locale = "en", Name = name, Desc = desc, Slug = name.ToLowerInvariant() });
        category.Translations.Add(new CategoryTranslation { Locale = "ar", Name = name + " ع", Desc = desc, Slug = name.ToLowerInvariant() + "-ar" });
        return category;
    }

    /// <summary>A verified product in <paramref name="categoryId"/> listed by a seeded store at <paramref name="price"/>.</summary>
    private static async Task<long> ListAsync(Ewan.Infrastructure.Data.AppDbContext db, long categoryId, long storeId, decimal price, string code)
    {
        var product = new Product { VerificationStatus = "verified", IsActive = true, Code = code, CreatedAt = DateTime.UtcNow };
        product.Translations.Add(new ProductTranslation { Locale = "en", Name = code });
        product.Translations.Add(new ProductTranslation { Locale = "ar", Name = code });
        product.Variants.Add(new ProductVariant { Quantity = 10, Price = price, Code = code + "-V", CreatedAt = DateTime.UtcNow });
        db.Products.Add(product);
        await db.SaveChangesAsync(Ct);
        db.ProductCategories.Add(new ProductCategory { ProductId = product.Id, CategoryId = categoryId });
        var listing = new ProviderListing { ProviderUserId = storeId, ProductId = product.Id, CreatedAt = DateTime.UtcNow };
        listing.Variants.Add(new ProviderListingVariant { ProductVariantId = product.Variants[0].Id, Quantity = 10, Price = price, LimitNum = 5, Code = code + "-P", CreatedAt = DateTime.UtcNow });
        db.ProviderListings.Add(listing);
        await db.SaveChangesAsync(Ct);
        return product.Id;
    }

    private static string Relative(string url) => new Uri(url).PathAndQuery;

    [Fact]
    public async Task Page_two_of_a_filtered_product_list_keeps_the_filters()
    {
        long leafId;
        await using (var db = api.CreateContext())
        {
            var root = await db.Categories.FirstAsync(c => c.ParentId == null, Ct);
            var leaf = NewCategory(root.Id, "Q03 Paged " + Next());
            db.Categories.Add(leaf);
            await db.SaveChangesAsync(Ct);
            leafId = leaf.Id;
            var store = await db.Users.Where(u => u.AccountType == AccountTypes.Provider && u.Provider != null).Select(u => u.Id).FirstAsync(Ct);
            for (var i = 1; i <= 40; i++)
            {
                await ListAsync(db, leafId, store, i * 10m, "Q03-P" + leafId.ToString(CultureInfo.InvariantCulture) + "-" + i.ToString(CultureInfo.InvariantCulture));
            }
        }

        // Prices 10..400; from 105 leaves 30 listings over two pages of 16 (40 unfiltered, three pages).
        var path = $"/api/client/category/{leafId}/products";
        var (status, first) = await api.SendAsync(HttpMethod.Get, path + "?sorted=price_low_to_high&from_price=105");
        status.Should().Be(HttpStatusCode.OK, first.ToJsonString());
        first["meta"]!["total"]!.GetValue<long>().Should().Be(30);
        var next = first["links"]!["next"]!.GetValue<string>();
        next.Should().Be($"http://ewan.test{path}?sorted=price_low_to_high&from_price=105&page=2", "the filters travel with the page (Laravel printed ?page=2 only)");
        first["links"]!["first"]!.GetValue<string>().Should().EndWith("?sorted=price_low_to_high&from_price=105&page=1");
        first["meta"]!["links"]![2]!["url"]!.GetValue<string>().Should().EndWith("?sorted=price_low_to_high&from_price=105&page=2");

        var (_, second) = await api.SendAsync(HttpMethod.Get, Relative(next));
        second["meta"]!["total"]!.GetValue<long>().Should().Be(30, "page 2 is still the filtered list");
        second["meta"]!["current_page"]!.GetValue<long>().Should().Be(2);
        second["data"]!.AsArray().Select(p => p!["product_details"]![0]!["price"]!.GetValue<double>()).Should().OnlyContain(p => p >= 105).And.HaveCount(14);
        second["links"]!["next"].Should().BeNull();

        // Legitimate case: an unfiltered list still prints ?page=N.
        var (_, plain) = await api.SendAsync(HttpMethod.Get, path);
        (plain["meta"]!["total"]!.GetValue<long>(), plain["links"]!["next"]!.GetValue<string>()).Should().Be((40L, $"http://ewan.test{path}?page=2"));
    }

    [Fact]
    public async Task A_positive_minimum_store_wallet_saves_and_absurd_values_are_still_refused()
    {
        var token = await SuperadminTokenAsync();
        JsonObject Settings(object minimum) => new()
        {
            ["app_percentage"] = 10,
            ["allowed_days_for_return"] = 7,
            ["min_provider_wallet"] = JsonValue.Create(minimum),
        };

        var (saved, body) = await api.SendAsync(HttpMethod.Post, "/api/dashboard/settings", Settings(100), token);
        saved.Should().Be(HttpStatusCode.OK, "Laravel's max:0 refused any positive minimum (F406): " + body.ToJsonString());
        body["message"]!.GetValue<string>().Should().Be("Data saved successfully", "F404: the raw key app/driver.auth.personal_info_added_successfully");
        await using (var db = api.CreateContext())
        {
            (await db.Settings.Where(s => s.Key == "min_provider_wallet").Select(s => s.Value).SingleAsync(Ct)).Should().Be("100");
        }

        foreach (var kept in new object[] { 0, -50 })
        {
            (await api.SendAsync(HttpMethod.Post, "/api/dashboard/settings", Settings(kept), token)).Status.Should().Be(HttpStatusCode.OK, $"{kept} saved before and still does");
        }

        var (refused, error) = await api.SendAsync(HttpMethod.Post, "/api/dashboard/settings", Settings(2000000), token);
        refused.Should().Be(HttpStatusCode.UnprocessableEntity);
        error["errors"]!["min_provider_wallet"]![0]!.GetValue<string>().Should().Be("The min provider wallet must be between -1000000 and 1000000.");
        (await api.SendAsync(HttpMethod.Post, "/api/dashboard/settings", Settings(0), token)).Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_category_with_sub_categories_or_products_is_not_deleted()
    {
        var token = await SuperadminTokenAsync();
        long parent, child, stocked, empty;
        await using (var db = api.CreateContext())
        {
            var main = NewCategory(null, "Q03 Main " + Next());
            var bare = NewCategory(null, "Q03 Bare " + Next());
            db.Categories.AddRange(main, bare);
            await db.SaveChangesAsync(Ct);
            var sub = NewCategory(main.Id, "Q03 Sub " + Next());
            db.Categories.Add(sub);
            await db.SaveChangesAsync(Ct);
            (parent, child, empty) = (main.Id, sub.Id, bare.Id);
            stocked = sub.Id;
            var store = await db.Users.Where(u => u.AccountType == AccountTypes.Provider && u.Provider != null).Select(u => u.Id).FirstAsync(Ct);
            await ListAsync(db, stocked, store, 50m, "Q03-D" + Next());
        }

        foreach (var (id, why) in new[] { (parent, "it has a sub-category"), (child, "it has a product") })
        {
            var (status, body) = await api.SendAsync(HttpMethod.Delete, $"/api/dashboard/category/{id}", token: token);
            (status, body["status"]!.GetValue<string>(), body["data"], body["messages"]!.GetValue<string>()).Should().Be(
                (HttpStatusCode.UnprocessableEntity, "fail", (JsonNode?)null, "This category has sub-categories or products. Move or delete them first."), why);
        }

        var (arabicStatus, arabic) = await api.SendAsync(HttpMethod.Delete, $"/api/dashboard/category/{parent}", token: token, locale: "ar");
        (arabicStatus, arabic["messages"]!.GetValue<string>()).Should().Be((HttpStatusCode.UnprocessableEntity, "لا يمكن حذف هذا القسم لأنه يحتوي على أقسام فرعية أو منتجات. انقلها أو احذفها أولاً."));
        await using (var db = api.CreateContext())
        {
            (await db.Categories.CountAsync(c => c.Id == parent || c.Id == child, Ct)).Should().Be(2, "nothing was deleted");
        }

        // Legitimate case: a category nothing uses is deleted as before.
        var (deleted, done) = await api.SendAsync(HttpMethod.Delete, $"/api/dashboard/category/{empty}", token: token);
        (deleted, done["status"]!.GetValue<string>(), done["messages"]!.GetValue<string>()).Should().Be((HttpStatusCode.OK, "success", "deleted successfully"));
        await using var check = api.CreateContext();
        (await check.Categories.AnyAsync(c => c.Id == empty, Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task The_apps_push_token_refresh_is_recorded_for_the_signed_in_account()
    {
        var (client, token) = await ClientAsync();
        var refreshed = "q03-fcm-" + Next();

        var (status, body) = await api.PostAsync("/api/contributor/fcm_update", new JsonObject { ["type"] = "ios", ["device_token"] = refreshed }, token);
        (status, body.ToJsonString()).Should().Be((HttpStatusCode.OK, """{"status":"success","data":null,"message":""}"""), "Laravel had no such route (F122)");
        await using (var db = api.CreateContext())
        {
            var device = await db.Devices.SingleAsync(d => d.DeviceToken == refreshed, Ct);
            (device.UserId, device.Type).Should().Be((client.Id, "ios"));
            (await db.Devices.CountAsync(d => d.UserId == client.Id, Ct)).Should().Be(2, "the login token stays; the refreshed one is added");
        }

        (await api.PostAsync("/api/contributor/fcm_update", new JsonObject { ["type"] = "ios", ["device_token"] = refreshed }, token)).Status.Should().Be(HttpStatusCode.OK, "sending the same token again changes nothing");
        var (invalid, errors) = await api.PostAsync("/api/contributor/fcm_update", new JsonObject { ["type"] = "windows" }, token);
        invalid.Should().Be(HttpStatusCode.UnprocessableEntity);
        errors["errors"]!.AsObject().Select(e => e.Key).Should().Equal("device_token", "type");
        var (anonymous, refusal) = await api.PostAsync("/api/contributor/fcm_update", new JsonObject { ["type"] = "ios", ["device_token"] = "x" });
        (anonymous, refusal["message"]!.GetValue<string>()).Should().Be((HttpStatusCode.Unauthorized, "Please log in first"));
        await using var check = api.CreateContext();
        (await check.Devices.CountAsync(d => d.UserId == client.Id, Ct)).Should().Be(2);
    }

    [Fact]
    public async Task English_answers_are_english_and_arabic_answers_stay_arabic()
    {
        var token = await SuperadminTokenAsync();

        // F503: the handler's not-found / sign-in texts were Arabic literals in every language.
        var (missing, english) = await api.SendAsync(HttpMethod.Get, "/api/dashboard/category/999999999", token: token);
        (missing, english["message"]!.GetValue<string>()).Should().Be((HttpStatusCode.NotFound, "No data found"));
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/category/999999999", token: token, locale: "ar")).Body["message"]!.GetValue<string>()
            .Should().Be("لم يتم العثور علي بيانات", "Laravel's Arabic text is kept for Arabic");
        (await api.SendAsync(HttpMethod.Get, "/api/client/profile")).Body["message"]!.GetValue<string>().Should().Be("Please log in first");
        (await api.SendAsync(HttpMethod.Get, "/api/client/profile", locale: "ar")).Body["message"]!.GetValue<string>().Should().Be("قم بتسجيل الدخول أولا");

        // F403: the dashboard's "something went wrong" line was Arabic in the English file (a country in use is refused).
        var (refused, failure) = await api.SendAsync(HttpMethod.Delete, "/api/dashboard/countries/1", token: token);
        (refused, failure["messages"]!.GetValue<string>()).Should().Be((HttpStatusCode.UnprocessableEntity, "The data was not saved, please try again"));
        (await api.SendAsync(HttpMethod.Delete, "/api/dashboard/countries/1", token: token, locale: "ar")).Body["messages"]!.GetValue<string>()
            .Should().Be("لم يتم حفظ البيانات رجاء المحاولة مره أخرى");

        // F503: pay_type_trans had no English line and answered the raw key.
        var (_, orders) = await api.SendAsync(HttpMethod.Get, "/api/dashboard/orders", token: token);
        var payTypes = orders["data"]!.AsArray().Select(o => o!["pay_type_trans"]!.GetValue<string>()).ToList();
        payTypes.Should().NotBeEmpty().And.OnlyContain(t => t == "Cash" || t == "Credit card" || t == "Wallet" || t == "Tabby" || t == "Tamara");
        var (_, arabicOrders) = await api.SendAsync(HttpMethod.Get, "/api/dashboard/orders", token: token, locale: "ar");
        arabicOrders["data"]!.AsArray().Select(o => o!["pay_type_trans"]!.GetValue<string>()).Should().OnlyContain(t => t == "نقدي" || t == "بطاقة اِئْتمان" || t == "محفظة" || t == "تابي" || t == "تمارا");

        // F513: verification answers were English literals in Arabic too.
        long pending;
        await using (var db = api.CreateContext())
        {
            var product = new Product { VerificationStatus = "pending", IsActive = true, Code = "Q03-V" + Next(), CreatedAt = DateTime.UtcNow };
            product.Translations.Add(new ProductTranslation { Locale = "en", Name = product.Code });
            db.Products.Add(product);
            await db.SaveChangesAsync(Ct);
            pending = product.Id;
        }

        const string Review = "/api/v2/dashboard/verification/products/";
        (await api.SendAsync(HttpMethod.Post, Review + pending + "/reject", new JsonObject { ["rejection_reason"] = "x" }, token, "ar")).Body["message"]!.GetValue<string>()
            .Should().Be("تم رفض المنتج");
        (await api.SendAsync(HttpMethod.Post, Review + pending + "/verify", new JsonObject(), token)).Body["message"]!.GetValue<string>()
            .Should().Be("Product has been verified successfully", "English keeps Laravel's text");

        // F308: validation messages named the field in Arabic in English answers.
        var (invalid, errors) = await api.SendAsync(HttpMethod.Post, "/api/dashboard/settings", new JsonObject(), token);
        invalid.Should().Be(HttpStatusCode.UnprocessableEntity);
        errors["errors"]!["app_percentage"]![0]!.GetValue<string>().Should().Be("The app percentage field is required.");
    }

    [Fact]
    public async Task The_sub_category_search_stays_inside_its_parent()
    {
        var token = await SuperadminTokenAsync();
        var word = "zq" + Next();
        long parent, inside, rootWithWord;
        await using (var db = api.CreateContext())
        {
            var main = NewCategory(null, "Q03 Women " + Next());
            var other = NewCategory(null, "Q03 Toys " + Next(), desc: "toys about " + word);
            db.Categories.AddRange(main, other);
            await db.SaveChangesAsync(Ct);
            var child = NewCategory(main.Id, "Q03 Dresses " + word);
            var unrelated = NewCategory(other.Id, "Q03 Dolls " + Next(), desc: "dolls " + word);
            db.Categories.AddRange(child, unrelated);
            await db.SaveChangesAsync(Ct);
            (parent, inside, rootWithWord) = (main.Id, child.Id, other.Id);
        }

        async Task<List<long>> SearchAsync(string query) =>
            (await api.SendAsync(HttpMethod.Get, "/api/dashboard/category?" + query, token: token)).Body["data"]!.AsArray().Select(c => c!["id"]!.GetValue<long>()).ToList();

        (await SearchAsync($"category_id={parent}&keyword={word}")).Should().Equal([inside], "F413: a description match from another level leaked into the sub-category list");
        (await SearchAsync($"keyword={word}")).Should().Equal([rootWithWord], "the main list searches main categories only, by name or description");
        (await SearchAsync($"category_id={parent}&keyword=Dresses")).Should().Contain(inside, "a name match inside the level is still found");
    }

    [Fact]
    public async Task The_feature_search_matches_part_of_a_name()
    {
        var token = await SuperadminTokenAsync();
        var name = "Material" + Next();
        long id;
        await using (var db = api.CreateContext())
        {
            var feature = new Feature { IsActive = true, CreatedAt = DateTime.UtcNow };
            feature.Translations.Add(new FeatureTranslation { Locale = "en", Name = name });
            feature.Translations.Add(new FeatureTranslation { Locale = "ar", Name = "خامة" });
            db.Features.Add(feature);
            await db.SaveChangesAsync(Ct);
            id = feature.Id;
        }

        async Task<List<long>> SearchAsync(string keyword) =>
            (await api.SendAsync(HttpMethod.Get, "/api/dashboard/feature?keyword=" + Uri.EscapeDataString(keyword), token: token)).Body["data"]!.AsArray().Select(f => f!["id"]!.GetValue<long>()).ToList();

        (await SearchAsync(name[3..^2])).Should().Equal([id], "F414: Laravel matched the whole name only");
        (await SearchAsync(name)).Should().Equal([id], "the whole name still matches");
        (await SearchAsync(name + "-none")).Should().BeEmpty();
    }
}
