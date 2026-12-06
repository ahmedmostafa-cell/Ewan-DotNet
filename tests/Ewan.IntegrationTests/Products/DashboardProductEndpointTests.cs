using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Ewan.Application.Identity;
using Ewan.Domain.Model;
using Ewan.Infrastructure.Seeding;
using Ewan.IntegrationTests.Auth;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Products;

/// <summary>
/// S-036 behaviour the seed-agnostic goldens cannot reach: uploads (the recorder sends no files), filters and sorts on
/// known rows, the feature formats (decision 4), variant updates by id (decision 5), deletes, and the dashboard provider
/// store/update decisions (7, 8) and products keyword (9).
/// </summary>
[Trait("Category", "S036")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class DashboardProductEndpointTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string P = "/api/dashboard/products";
    private const string V = "/api/dashboard/provider";
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";
    private static int _sequence = 900;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static int Next() => Interlocked.Increment(ref _sequence);

    private static string S(long value) => value.ToString(CultureInfo.InvariantCulture);

    private sealed record Catalog(int N, long Gadgets, long Lamps, long Books, long Novels, long Color, long Size, long Feature, long Value, long OtherValue);

    private async Task<string> AdminAsync()
    {
        var (_, body) = await api.PostAsync("/api/dashboard/login", new JsonObject { ["email"] = "superadmin@ewan.test", ["password"] = SimulationSeeder.DemoPassword });
        return body["data"]!["token"]!.GetValue<string>();
    }

    private static Category NewCategory(string name, long? parent, bool active = true) => new()
    {
        ParentId = parent,
        HaveColor = true,
        HaveSize = true,
        IsActive = active,
        ProviderAddProduct = true,
        CreatedAt = DateTime.UtcNow,
        Translations = { new CategoryTranslation { Locale = "ar", Name = name + " ar", Slug = name }, new CategoryTranslation { Locale = "en", Name = name, Slug = name } },
    };

    private async Task<Catalog> CatalogAsync()
    {
        var n = Next();
        await using var db = api.CreateContext();
        var gadgets = NewCategory($"DashGadgets{n}", null);
        var books = NewCategory($"DashBooks{n}", null);
        db.Categories.AddRange(gadgets, books);
        await db.SaveChangesAsync(Ct);
        var lamps = NewCategory($"DashLamps{n}", gadgets.Id);
        var novels = NewCategory($"DashNovels{n}", books.Id);
        db.Categories.AddRange(lamps, novels);
        var feature = new Feature { IsActive = true, Translations = { new FeatureTranslation { Locale = "en", Name = "Power" + n }, new FeatureTranslation { Locale = "ar", Name = "قوة" } } };
        feature.Values.Add(new FeatureValue { Translations = { new FeatureValueTranslation { Locale = "en", Name = "Low" }, new FeatureValueTranslation { Locale = "ar", Name = "منخفض" } } });
        feature.Values.Add(new FeatureValue { Translations = { new FeatureValueTranslation { Locale = "en", Name = "High" } } });
        db.Features.Add(feature);
        await db.SaveChangesAsync(Ct);
        var color = await db.Colors.OrderBy(c => c.Id).Select(c => c.Id).FirstAsync(Ct);
        var size = await db.Sizes.OrderBy(s => s.Id).Select(s => s.Id).FirstAsync(Ct);
        db.CategorySizes.Add(new CategorySize { CategoryId = lamps.Id, SizeId = size });
        await db.SaveChangesAsync(Ct);
        return new Catalog(n, gadgets.Id, lamps.Id, books.Id, novels.Id, color, size, feature.Id, feature.Values[0].Id, feature.Values[1].Id);
    }

    private async Task<User> ProviderUserAsync(bool store = true)
    {
        var phone = "519" + Next().ToString("D6", CultureInfo.InvariantCulture);
        await using var db = api.CreateContext();
        var user = new User
        {
            AccountType = AccountTypes.Provider,
            FullName = "Dash " + phone,
            Email = "d" + phone + "@ewan.test",
            PhoneCode = "966",
            Phone = phone,
            Password = LaravelPasswordHasher.Hash("Secret12!"),
            IsActive = true,
            CountryId = 1,
            Provider = store ? new Provider { StoreName = "Dash store " + phone, Email = "ds" + phone + "@ewan.test", PhoneCode = "966", Phone = phone, RegisterCompleteStep = 2 } : null,
        };
        db.Users.Add(user);
        await db.SaveChangesAsync(Ct);
        return user;
    }

    /// <summary>A multipart request (PUT/PATCH through <c>_method</c>) with PNGs under <paramref name="files"/>.</summary>
    private async Task<(HttpStatusCode Status, JsonNode Body)> FormAsync(string method, string path, List<(string Name, string Value)> fields, string[] files, string token)
    {
        using var client = api.Factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Host = "ewan.test";
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.AcceptLanguage.Add(new StringWithQualityHeaderValue("en"));
        using var form = new MultipartFormDataContent();
        foreach (var (name, value) in method == "POST" ? fields : [.. fields, ("_method", method)])
        {
            form.Add(new StringContent(value, Encoding.UTF8), name);
        }

        foreach (var name in files)
        {
            var file = new ByteArrayContent(Convert.FromBase64String(Png));
            file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            form.Add(file, name, "photo.png");
        }

        request.Content = form;
        using var response = await client.SendAsync(request, Ct);
        return (response.StatusCode, JsonNode.Parse(await response.Content.ReadAsStringAsync(Ct))!);
    }

    private string Public(string path) => Path.Combine(api.StorageRoot, "public", path);

    private static long[] Ids(JsonNode body) => body["data"]!.AsArray().Select(p => p!["id"]!.GetValue<long>()).ToArray();

    private async Task<long[]> ListAsync(string path, string token)
    {
        var (status, body) = await api.SendAsync(HttpMethod.Get, path, token: token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        return Ids(body);
    }

    private static List<(string Name, string Value)> Names(int n, string name) =>
        [("ar[name]", $"{name}{n} ar"), ("ar[desc]", $"{name} وصف"), ("en[name]", $"{name}{n}"), ("en[desc]", $"{name} desc")];

    /// <summary>A product row with a variant whose <c>features</c> is <paramref name="features"/>.</summary>
    private async Task<long> RawAsync(long? owner, string code, string status, long category, string? features = null, long? revisionOf = null, string? name = null,
        int? ordering = null, bool active = true)
    {
        await using var db = api.CreateContext();
        var product = new Product
        {
            OwnerProviderUserId = owner,
            Code = code,
            VerificationStatus = status,
            RevisionOfProductId = revisionOf,
            Ordering = ordering,
            IsActive = active,
            ReviewedAt = status == "verified" ? DateTime.UtcNow : null,
            RejectedReason = status == "rejected" ? "blurry" : null,
        };
        product.Translations.Add(new ProductTranslation { Locale = "en", Name = name ?? code, Desc = code + " desc" });
        product.Variants.Add(new ProductVariant { Price = 10, Quantity = 3, Features = features });
        db.Products.Add(product);
        await db.SaveChangesAsync(Ct);
        db.ProductCategories.Add(new ProductCategory { ProductId = product.Id, CategoryId = category });
        await db.SaveChangesAsync(Ct);
        return product.Id;
    }

    [Fact]
    public async Task Store_with_variant_media_then_updates_replace_and_add()
    {
        var token = await AdminAsync();
        var c = await CatalogAsync();
        var owner = await ProviderUserAsync();
        var fields = Names(c.N, "Lamp");
        fields.AddRange(
        [
            ("provider_id", S(owner.Id)), ("category_ids[0]", S(c.Lamps)), ("is_active", "1"), ("ordering", "4"), ("code", $"DSH-{c.N}"),
            ("product_details[0][color_id]", S(c.Color)), ("product_details[0][size_id]", S(c.Size)), ("product_details[0][quantity]", "5"),
            ("product_details[0][limit_num]", S(c.Size)), ("product_details[0][price]", "50"), ("product_details[0][offer_price]", "40"),
            ("product_details[0][code]", $"V-{c.N}"), ("product_details[0][features][0][feature_id]", S(c.Feature)),
            ("product_details[0][features][0][value_id]", S(c.Value)),
        ]);
        var (status, body) = await FormAsync("POST", P, fields, ["product_details[0][media][0][image]", "size_guide"], token);
        (status, body["message"]!.GetValue<string>()).Should().Be((HttpStatusCode.OK, "added successfully"), body.ToJsonString());
        var data = body["data"]!;
        var id = data["id"]!.GetValue<long>();
        (data["is_active"]!.GetValue<bool>(), data["ordering"]!.GetValue<long>(), data["verification_status"], data["provider"]!["id"]!.GetValue<long>())
            .Should().Be((true, 4L, null, owner.Id), "the store answer prints the in-memory model");
        data["size_guide"]!.GetValue<string>().Should().Contain($"/storage/images/products/{id}/");
        var detail = data["product_details"]![0]!;
        (detail["color"]!["id"]!.GetValue<long>(), detail["size"]!["id"]!.GetValue<long>()).Should().Be((c.Color, c.Size));
        detail["size"]!["categories"]!.AsArray().Select(x => x!["id"]!.GetValue<long>()).Should().Contain(c.Lamps);
        var feature = detail["features"]![0]!;
        (feature["feature"]!["id"]!.GetValue<long>(), feature["value"]!["value"]!.GetValue<string>(), feature["values"]!.AsArray().Count).Should().Be((c.Feature, "Low", 2));
        detail["media"]!.AsArray().Should().ContainSingle();

        long variantId;
        string variantImage;
        long imageId;
        await using (var db = api.CreateContext())
        {
            var product = await db.Products.Include(p => p.Variants).Include(p => p.Images).SingleAsync(p => p.Id == id, Ct);
            (product.VerificationStatus, product.IsActive, product.Ordering).Should().Be(("pending", true, (int?)4));
            var variant = product.Variants.Single();
            variantId = variant.Id;
            (variant.Quantity, variant.LimitNum, variant.Price, variant.OfferPrice, variant.Code).Should().Be((5, (int?)c.Size, 50m, (decimal?)40m, $"V-{c.N}"));
            var image = product.Images.Single(i => i.Option == "product_detail");
            (imageId, variantImage) = (image.Id, image.File);
            File.Exists(Public($"images/products/{id}/{variantId}/{variantImage}")).Should().BeTrue();
        }

        // A detail naming product_detail_id updates that variant (decision 5); its image_id replaces that image; a detail
        // without an id adds a variant; categories are kept when not sent.
        (status, body) = await FormAsync("PUT", $"{P}/{id}",
        [
            ("provider_id", S(owner.Id)), ("en[name]", "Lamp renamed"), ("product_details[0][product_detail_id]", S(variantId)), ("product_details[0][quantity]", "9"),
            ("product_details[0][media][0][image_id]", S(imageId)), ("product_details[1][quantity]", "2"), ("ordering", ""), ("code", ""),
        ], ["product_details[0][media][0][image]", "product_details[1][media][0][image]"], token);
        (status, body["message"]!.GetValue<string>()).Should().Be((HttpStatusCode.OK, "update successfully"), body.ToJsonString());
        (body["data"]!["en"]!["name"]!.GetValue<string>(), body["data"]!["en"]!["desc"]!.GetValue<string>(), body["data"]!["ordering"]!.GetValue<long>(), body["data"]!["code"])
            .Should().Be(("Lamp renamed", "Lamp desc", 0L, null), "unsent translation fields stay; sent empty columns clear");
        body["data"]!["categories"]![0]!["id"]!.GetValue<long>().Should().Be(c.Lamps);
        await using (var db = api.CreateContext())
        {
            var variants = await db.ProductVariants.Where(v => v.ProductId == id).OrderBy(v => v.Id).ToListAsync(Ct);
            variants.Select(v => v.Quantity).Should().Equal(9, 2);
            variants[0].Features.Should().BeNull("a detail without features clears them, like the features => null Laravel wrote");
            var replaced = await db.ProductImages.SingleAsync(i => i.Id == imageId, Ct);
            replaced.File.Should().NotBe(variantImage);
            File.Exists(Public($"images/products/{id}/{variantId}/{variantImage}")).Should().BeFalse("the replaced file is deleted");
            (await db.ProductImages.CountAsync(i => i.ProductVariantId == variants[1].Id, Ct)).Should().Be(1);
        }

        // products_image adds, then replaces by image_id; a new size guide replaces the old; categories sync when sent.
        (status, body) = await FormAsync("PATCH", $"{P}/{id}", [("provider_id", S(owner.Id)), ("category_ids[0]", S(c.Gadgets))], ["products_image[0][image]", "size_guide"], token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        var productImage = body["data"]!["media"]![0]!["id"]!.GetValue<long>();
        body["data"]!["categories"]![0]!["id"]!.GetValue<long>().Should().Be(c.Gadgets);
        (status, body) = await FormAsync("PATCH", $"{P}/{id}", [("provider_id", S(owner.Id)), ("products_image[0][image_id]", S(productImage))], ["products_image[0][image]"], token);
        status.Should().Be(HttpStatusCode.OK);
        body["data"]!["media"]!.AsArray().Select(m => m!["id"]!.GetValue<long>()).Should().Equal(productImage);
        await using (var db = api.CreateContext())
        {
            (await db.ProductImages.CountAsync(i => i.ProductId == id && i.Option == "size_guide", Ct)).Should().Be(1);
        }

        var (_, listed) = await api.SendAsync(HttpMethod.Get, $"{P}?provider_id={owner.Id}", token: token);
        listed["data"]![0]!["media"]!.AsArray().Select(m => m!["id"]!.GetValue<long>()).Should().Equal(productImage);

        // JSON nulls clear what they name: the variant's columns (quantity and price read 0) and a translation's desc.
        (status, body) = await api.SendAsync(HttpMethod.Put, $"{P}/{id}", new JsonObject
        {
            ["provider_id"] = owner.Id,
            ["en"] = new JsonObject { ["desc"] = null },
            ["product_details"] = new JsonArray(new JsonObject
            {
                ["product_detail_id"] = variantId,
                ["color_id"] = null,
                ["size_id"] = null,
                ["quantity"] = null,
                ["limit_num"] = null,
                ["price"] = null,
                ["offer_price"] = null,
                ["code"] = null,
                ["features"] = new JsonArray(new JsonObject { ["feature_id"] = c.Feature, ["value_id"] = c.Value, ["note"] = null }),
            }),
        }, token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body["data"]!["en"]!["desc"].Should().BeNull();
        await using (var db = api.CreateContext())
        {
            var cleared = await db.ProductVariants.SingleAsync(v => v.Id == variantId, Ct);
            (cleared.ColorId, cleared.SizeId, cleared.Quantity, cleared.LimitNum, cleared.Price, cleared.OfferPrice, cleared.Code)
                .Should().Be(((long?)null, (long?)null, 0, (int?)null, 0m, (decimal?)null, (string?)null));
            cleared.Features.Should().Be($$"""[{"feature_id":"{{c.Feature}}","value_id":"{{c.Value}}","note":null}]""");
        }

        // ProductRequest's refusals answer before validation: categories under two roots.
        (status, body) = await api.SendAsync(HttpMethod.Post, P, new JsonObject { ["category_ids"] = new JsonArray(c.Lamps, c.Novels) }, token);
        (status, body["status"]!.GetValue<string>()).Should().Be((HttpStatusCode.UnprocessableEntity, "fail"));

        // Another product's image cannot be replaced (decision 5); the provider must exist (Laravel's caught 422).
        var other = await RawAsync(owner.Id, $"DSH-OTHER-{c.N}", "pending", c.Lamps);
        (status, _) = await FormAsync("PATCH", $"{P}/{other}", [("provider_id", S(owner.Id)), ("products_image[0][image_id]", S(productImage))], ["products_image[0][image]"], token);
        status.Should().Be(HttpStatusCode.NotFound);
        (status, body) = await api.SendAsync(HttpMethod.Put, $"{P}/{id}", new JsonObject { ["provider_id"] = 999999999 }, token);
        (status, body["status"]!.GetValue<string>()).Should().Be((HttpStatusCode.UnprocessableEntity, "fail"), "Laravel's caught failure");
        (status, body) = await api.SendAsync(HttpMethod.Put, $"{P}/{id}", new JsonObject { ["provider_id"] = owner.Id, ["code"] = $"DSH-OTHER-{c.N}" }, token);
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        body["errors"]!.AsObject().Select(e => e.Key).Should().Equal(["code"]);
        (await api.SendAsync(HttpMethod.Put, $"{P}/{other}", new JsonObject { ["provider_id"] = owner.Id, ["code"] = $"DSH-OTHER-{c.N}" }, token)).Status
            .Should().Be(HttpStatusCode.OK, "its own code is free");
        (status, body) = await api.SendAsync(HttpMethod.Put, $"{P}/{other}", new JsonObject
        {
            ["provider_id"] = owner.Id,
            ["product_details"] = new JsonArray(new JsonObject { ["product_detail_id"] = variantId }),
        }, token);
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        body["errors"]!.AsObject().Select(e => e.Key).Should().Equal(["product_details.0.product_detail_id"],
            "a variant of another product does not exist for this one");
    }

    [Fact]
    public async Task Lists_filter_and_sort_known_rows_and_print_every_feature_format()
    {
        var token = await AdminAsync();
        var c = await CatalogAsync();
        var owner = await ProviderUserAsync();
        var tag = $"DSHL{c.N}";
        var objects = $$"""[{"feature_id":{{c.Feature}},"value_id":"{{c.OtherValue}}"}]""";
        var a = await RawAsync(owner.Id, tag + "-A", "verified", c.Lamps, objects, name: tag + " alpha", ordering: 2);
        var b = await RawAsync(owner.Id, tag + "-B", "pending", c.Novels, "[1, 2]", name: tag + " beta", ordering: 1, active: false);
        var keyed = await RawAsync(null, tag + "-K", "rejected", c.Lamps, """{"x":{"feature_id":999999,"value_id":999999}}""", name: tag + " gamma");
        var empty = await RawAsync(owner.Id, tag + "-E", "verified", c.Books, "[]", name: tag + " delta");
        var revision = await RawAsync(owner.Id, tag + "-R", "pending", c.Lamps, "7", revisionOf: a, name: tag + " revision");

        var list = $"{P}?keyword={tag}";
        (await ListAsync(list, token)).Should().Equal(revision, empty, keyed, b, a);
        (await ListAsync($"{list}&provider_id={owner.Id}&verification_status=verified", token)).Should().Equal(empty, a);
        (await ListAsync($"{P}?code={tag}-B", token)).Should().Equal(b);
        (await ListAsync($"{list}&needs_verification=1", token)).Should().Equal([revision, b, a], (x, y) => x == y, "pending rows and originals with a pending revision");
        (await ListAsync($"{list}&needs_verification=true", token)).Should().HaveCount(3);
        (await ListAsync($"{list}&needs_verification=0", token)).Should().HaveCount(5);
        (await ListAsync($"{list}&needs_verification=yes", token)).Should().HaveCount(5, "PHP's loose comparison: neither 1 nor 'true'");
        (await ListAsync($"{list}&category_id={c.Gadgets}", token)).Should().Equal([revision, keyed, a], (x, y) => x == y, "a root lists its leaves' products");
        (await ListAsync($"{list}&category_id={c.Novels}", token)).Should().Equal([b], (x, y) => x == y, "a leaf lists its own products (decision 3)");
        (await ListAsync($"{list}&category_id=999999", token)).Should().HaveCount(5, "an unknown category does not filter");
        (await ListAsync($"{list}&sort=ordering&order=asc", token)).Should().Equal(keyed, empty, revision, b, a);
        (await ListAsync($"{list}&sort=ordering&order=desc", token)).Should().Equal(a, b, revision, empty, keyed);
        (await ListAsync($"{list}&sort=code&order=ASC", token)).Should().Equal(a, b, empty, keyed, revision);
        (await ListAsync($"{list}&sort=code", token)).Should().Equal(revision, keyed, empty, b, a);
        (await ListAsync($"{list}&sort=is_active&order=asc", token))[0].Should().Be(b);
        (await ListAsync($"{list}&sort=is_active", token)).Last().Should().Be(b);
        (await ListAsync($"{list}&sort=verification_status&order=asc", token))[0].Should().Be(b);
        (await ListAsync($"{list}&sort=verification_status", token))[0].Should().Be(empty);
        (await ListAsync($"{list}&sort=created_at&order=asc", token)).Should().Equal(a, b, keyed, empty, revision);
        (await ListAsync($"{list}&sort=created_at", token)).Should().Equal(revision, empty, keyed, b, a);
        (await ListAsync($"{list}&sort=id&order=asc", token)).Should().Equal(a, b, keyed, empty, revision);
        (await ListAsync($"{list}&sort=password&order=sideways", token)).Should().Equal([revision, empty, keyed, b, a], (x, y) => x == y,
            "an unknown column sorts by id and an unknown direction descends (decision 2)");

        var (_, page) = await api.SendAsync(HttpMethod.Get, list, token: token);
        var rows = page["data"]!.AsArray();
        rows[0]!["parent"]!["id"]!.GetValue<long>().Should().Be(a, "a revision names its original");
        rows[2]!["provider"].Should().BeNull("a product without an owner prints no provider");
        (rows[4]!["is_verified"]!.GetValue<bool>(), rows[4]!["has_pending_update"]!.GetValue<bool>(), rows[4]!["pending_child_id"]!.GetValue<long>())
            .Should().Be((true, true, revision));
        rows[4]!["verification_date"]!.GetValue<string>().Should().MatchRegex(@"^\d{4}-\d{2}-\d{2}$");

        (await ListAsync($"/api/dashboard/products_without_paginate?name={tag}", token)).Should().Equal(a, b, keyed, empty, revision);
        (await ListAsync($"/api/dashboard/products_without_paginate?name={tag}&code={tag}-E", token)).Should().Equal(empty);
        (await ListAsync($"/api/dashboard/category/{c.Gadgets}/products", token)).Should().Equal(revision, keyed, a);
        (await ListAsync($"/api/dashboard/category/{c.Books}/products", token)).Should().Equal([b], (x, y) => x == y, "a root lists its leaves' products only");
        (await ListAsync("/api/dashboard/category/999999/products", token)).Should().BeEmpty("an unknown category lists nothing (decision 3)");

        // The features JSON in every shape: objects, plain ids (decision 4), a keyed map, an empty list, a scalar.
        async Task<JsonNode?> FeaturesAsync(long product) =>
            (await api.SendAsync(HttpMethod.Get, $"{P}/{product}", token: token)).Body["data"]!["product_details"]![0]!["features"];
        var printed = (await FeaturesAsync(a))![0]!;
        (printed["feature"]!["name"]!.GetValue<string>(), printed["value"]!["id"]!.GetValue<long>()).Should().Be(($"Power{c.N}", c.OtherValue));
        var plain = (await FeaturesAsync(b))!.AsArray();
        plain.Should().HaveCount(2);
        (plain[0]!["feature"], plain[0]!["value"], plain[0]!["values"]!.AsArray().Count).Should().Be((null, null, 0));
        var missing = (await FeaturesAsync(keyed))![0]!;
        (missing["feature"], missing["value"]).Should().Be((null, null));
        (await FeaturesAsync(empty)).Should().BeNull();
        (await FeaturesAsync(revision)).Should().BeNull();
        var (_, shown) = await api.SendAsync(HttpMethod.Get, $"{P}/{revision}", token: token);
        shown["data"]!["parent"]!["code"]!.GetValue<string>().Should().Be(tag + "-A");
        (await api.SendAsync(HttpMethod.Get, $"{P}/{keyed}", token: token, locale: "ar")).Body["data"]!["verification_comment"]!.GetValue<string>().Should().Be("blurry");
    }

    [Fact]
    public async Task Orders_and_ratings_feed_the_counts_and_deletes_remove_files()
    {
        var token = await AdminAsync();
        long sold;
        await using (var db = api.CreateContext())
        {
            // A seeded product whose listing variants were ordered.
            sold = await (from i in db.OrderItems
                          join v in db.ProviderListingVariants on i.ProviderListingVariantId equals v.Id
                          join l in db.ProviderListings on v.ProviderListingId equals l.Id
                          join p in db.Products on l.ProductId equals p.Id
                          select p.Id).FirstAsync(Ct);
        }

        var (_, body) = await api.SendAsync(HttpMethod.Get, $"{P}/{sold}", token: token);
        body["data"]!["number_of_orders"]!.GetValue<long>().Should().BeGreaterThan(0);

        var c = await CatalogAsync();
        var owner = await ProviderUserAsync();
        var fields = Names(c.N, "Gone");
        fields.AddRange([("provider_id", S(owner.Id)), ("category_ids[0]", S(c.Lamps)), ("product_details[0][quantity]", "1")]);
        var (status, stored) = await FormAsync("POST", P, fields, ["product_details[0][media][0][image]", "size_guide"], token);
        status.Should().Be(HttpStatusCode.OK, stored.ToJsonString());
        var id = stored["data"]!["id"]!.GetValue<long>();
        var variant = stored["data"]!["product_details"]![0]!["id"]!.GetValue<long>();
        (stored["data"]!["is_active"]!.GetValue<bool>(), stored["data"]!["ordering"]!.GetValue<long>()).Should().Be((false, 0L), "unsent columns read null in memory");
        (status, stored) = await FormAsync("PATCH", $"{P}/{id}", [("provider_id", S(owner.Id))], ["products_image[0][image]"], token);
        status.Should().Be(HttpStatusCode.OK);
        var productImage = stored["data"]!["media"]![0]!["id"]!.GetValue<long>();

        // updateQuantity: validated before the lookup; the stock grows.
        (status, body) = await api.SendAsync(HttpMethod.Patch, $"{P}/{id}/details/{variant}", new JsonObject { ["quantity"] = 0 }, token);
        (status, body["errors"]!.AsObject().Select(e => e.Key).Single()).Should().Be((HttpStatusCode.UnprocessableEntity, "quantity"));
        (status, body) = await api.SendAsync(HttpMethod.Patch, $"{P}/{id}/details/{variant}", new JsonObject { ["quantity"] = "4.9" }, token);
        (status, body["message"]!.GetValue<string>()).Should().Be((HttpStatusCode.OK, "dashboard.update.success"));
        (await api.SendAsync(HttpMethod.Patch, $"{P}/{sold}/details/{variant}", new JsonObject { ["quantity"] = 1 }, token)).Status.Should().Be(HttpStatusCode.NotFound);

        string[] files;
        await using (var db = api.CreateContext())
        {
            (await db.ProductVariants.SingleAsync(v => v.Id == variant, Ct)).Quantity.Should().Be(5);
            files = await db.ProductImages.Where(i => i.ProductId == id)
                .Select(i => i.ProductVariantId == null ? $"images/products/{id}/{i.File}" : $"images/products/{id}/{i.ProductVariantId}/{i.File}").ToArrayAsync(Ct);
        }

        files.Should().HaveCount(3).And.OnlyContain(f => File.Exists(Public(f)));
        (await api.SendAsync(HttpMethod.Delete, $"{P}/images/{productImage}", token: token)).Body["messages"]!.GetValue<string>().Should().Be("deleted successfully");
        (await api.SendAsync(HttpMethod.Delete, $"{P}/{sold}/details/{variant}", token: token)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendAsync(HttpMethod.Delete, $"{P}/{id}/details/{variant}", token: token)).Status.Should().Be(HttpStatusCode.OK);
        await using (var db = api.CreateContext())
        {
            (await db.ProductVariants.AnyAsync(v => v.Id == variant, Ct)).Should().BeFalse("the variant is soft-deleted");
            (await db.ProductImages.Where(i => i.ProductId == id).Select(i => i.Option).ToListAsync(Ct)).Should().Equal(["size_guide"], (x, y) => x == y);
        }

        files.Count(f => File.Exists(Public(f))).Should().Be(1, "only the size guide is left");
        (await api.SendAsync(HttpMethod.Delete, $"{P}/{id}", token: token)).Status.Should().Be(HttpStatusCode.OK);
        files.Should().OnlyContain(f => !File.Exists(Public(f)));
        (await api.SendAsync(HttpMethod.Get, $"{P}/{id}", token: token)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendAsync(HttpMethod.Delete, $"{P}/{id}", token: token)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendAsync(HttpMethod.Delete, $"{P}/images/{productImage}", token: token)).Status.Should().Be(HttpStatusCode.NotFound);
    }

    private static List<(string Name, string Value)> ProviderForm(int n, long category) =>
    [
        ("full_name", "Dash Provider " + n), ("password", "Secret12!"), ("email", $"dashp{n}@ewan.test"), ("country_id", "1"),
        ("phone", "٠5" + (70000000 + n).ToString(CultureInfo.InvariantCulture)), ("is_active", "1"), ("store_name", "Dash Store " + n),
        ("category_ids[0]", S(category)), ("provider_country_id", "1"), ("city_id", "1"), ("district_id", "1"), ("location_instruction", "Gate 4"),
        ("lat", "24.5"), ("lng", "46.25"), ("location_description", "Olaya"), ("is_open", "1"), ("provider_email", $"dashs{n}@ewan.test"),
        ("provider_phone", (571000000 + n).ToString(CultureInfo.InvariantCulture)),
    ];

    [Fact]
    public async Task Provider_store_update_show_and_products()
    {
        var token = await AdminAsync();
        var c = await CatalogAsync();
        var (status, body) = await FormAsync("POST", V, ProviderForm(c.N, c.Lamps), ["avatar", "image"], token);
        (status, body["message"]!.GetValue<string>()).Should().Be((HttpStatusCode.OK, "added successfully"), body.ToJsonString());
        var data = body["data"]!;
        var id = data["id"]!.GetValue<long>();
        (data["phone"]!.GetValue<string>(), data["store_data"]!["phone"]!.GetValue<string>(), data["store_data"]!["phone_code"]!.GetValue<string>())
            .Should().Be((S(570000000 + c.N), S(571000000 + c.N), "966"), "the store's phone is provider_phone (decision 7)");
        data["avatar"]!.GetValue<string>().Should().Contain("/images/user/", "decision 7: uploads are kept");
        data["store_data"]!["image"]!.GetValue<string>().Should().Contain("/images/providers/");
        (data["store_data"]!["city"]!["id"]!.GetValue<long>(), data["store_data"]!["district"]!["id"]!.GetValue<long>()).Should().Be((1L, 1L));
        data["categories"]!.AsArray().Should().BeEmpty("without provider_id the resource reads the admin's categories");
        await using (var db = api.CreateContext())
        {
            (await db.Wallets.CountAsync(w => w.UserId == id, Ct)).Should().Be(1);
            (await db.ProviderCategories.Where(pc => pc.ProviderUserId == id).Select(pc => pc.CategoryId).OrderBy(x => x).ToListAsync(Ct))
                .Should().Equal([c.Gadgets, c.Lamps], (x, y) => x == y, "the chosen category and its parent");
        }

        var (_, shown) = await api.SendAsync(HttpMethod.Get, $"{V}/{id}?provider_id={id}", token: token);
        (shown["data"]!["categories"]![0]!["id"]!.GetValue<long>(), shown["data"]!["categories"]![0]!["name_en"]!.GetValue<string>())
            .Should().Be((c.Lamps, $"DashLamps{c.N}"), "with provider_id the provider's chosen categories print");

        (status, body) = await FormAsync("POST", V, ProviderForm(c.N, c.Lamps), [], token);
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        body["errors"]!.AsObject().Select(e => e.Key).Should().Equal(["email", "phone", "provider_email", "provider_phone"]);

        // An update without country_id keeps the account's phone code and country (decision 8); uploads replace files.
        string avatar, image;
        await using (var db = api.CreateContext())
        {
            var user = await db.Users.Include(u => u.Provider).SingleAsync(u => u.Id == id, Ct);
            (avatar, image) = (user.AvatarFile!, user.Provider!.ImageFile!);
        }

        (status, body) = await FormAsync("PUT", $"{V}/{id}",
            [("category_ids[0]", S(c.Novels)), ("full_name", "Renamed " + c.N), ("is_open", "0"), ("lat", "21.25"), ("password", "Better12!"), ("is_active", "0")],
            ["avatar", "image"], token);
        (status, body["message"]!.GetValue<string>()).Should().Be((HttpStatusCode.OK, "update successfully"), body.ToJsonString());
        data = body["data"]!;
        (data["phone_code"]!.GetValue<string>(), data["country"]!["id"]!.GetValue<long>(), data["is_active"]!.GetValue<bool>(), data["store_data"]!["is_open"]!.GetValue<bool>(),
                data["store_data"]!["lat"]!.GetValue<double>(), data["store_data"]!["lng"]!.GetValue<double>())
            .Should().Be(("966", 1L, false, false, 21.25, 46.25));
        File.Exists(Public("images/user/" + avatar)).Should().BeFalse();
        File.Exists(Public("images/providers/" + image)).Should().BeFalse();
        await using (var db = api.CreateContext())
        {
            (await db.ProviderCategories.Where(pc => pc.ProviderUserId == id).Select(pc => pc.CategoryId).OrderBy(x => x).ToListAsync(Ct))
                .Should().Equal([c.Gadgets, c.Books, c.Novels], (x, y) => x == y, "chosen categories are replaced; parents stay linked");
        }

        (status, body) = await api.SendAsync(HttpMethod.Put, $"{V}/{id}",
            new JsonObject { ["category_ids"] = new JsonArray(c.Lamps, c.Novels), ["country_id"] = 1, ["email"] = $"dashp{c.N}@ewan.test" }, token);
        status.Should().Be(HttpStatusCode.OK, "its own email is free");
        (await api.SendAsync(HttpMethod.Get, $"{V}/{id}?provider_id={id}", token: token)).Body["data"]!["categories"]!.AsArray()
            .Select(x => x!["id"]!.GetValue<long>()).Should().Equal(c.Lamps, c.Novels);

        // Without countries the phone codes are unknown: the uniqueness checks run with an empty code, the limit is 9 digits.
        (status, body) = await api.SendAsync(HttpMethod.Post, V, new JsonObject { ["phone"] = "512345678", ["provider_phone"] = "512345678" }, token);
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        body["errors"]!["phone"].Should().BeNull("nine digits and free");

        // Providers without a store, unknown providers and non-providers.
        var bare = await ProviderUserAsync(store: false);
        await using (var db = api.CreateContext())
        {
            (await db.Users.SingleAsync(u => u.Id == bare.Id, Ct)).CountryId = null;
            await db.SaveChangesAsync(Ct);
        }

        var (_, bareBody) = await api.SendAsync(HttpMethod.Get, $"{V}/{bare.Id}", token: token);
        (bareBody["data"]!["store_data"]!.AsArray().Count, bareBody["data"]!["country"]).Should().Be((0, null));
        (await api.SendAsync(HttpMethod.Put, $"{V}/{bare.Id}", new JsonObject { ["category_ids"] = new JsonArray(c.Lamps) }, token)).Status
            .Should().Be(HttpStatusCode.NotFound, "decision 8");
        (await api.SendAsync(HttpMethod.Put, $"{V}/999999999", new JsonObject(), token)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendAsync(HttpMethod.Get, $"{V}/1", token: token)).Status.Should().Be(HttpStatusCode.NotFound, "the admin is not a provider");

        // A soft-deleted account's email is free (the rule and the live-rows index both skip it).
        var gone = await ProviderUserAsync();
        await using (var db = api.CreateContext())
        {
            (await db.Users.SingleAsync(u => u.Id == gone.Id, Ct)).DeletedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(Ct);
        }

        var reused = ProviderForm(Next(), c.Lamps).Select(f => f.Name == "email" ? ("email", gone.Email!) : f).ToList();
        (status, body) = await FormAsync("POST", V, reused, [], token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());

        // A value the rules accept but the column refuses (lat beyond decimal(10,7)): Laravel's caught 422 on update.
        (status, body) = await api.SendAsync(HttpMethod.Put, $"{V}/{id}", new JsonObject { ["category_ids"] = new JsonArray(c.Lamps), ["lat"] = "5000" }, token);
        (status, body["status"]!.GetValue<string>()).Should().Be((HttpStatusCode.UnprocessableEntity, "fail"));

        // provider_products: the listed products, newest first, with the keyword filter (decision 9).
        var owner = await ProviderUserAsync();
        var first = await RawAsync(owner.Id, $"DPP-{c.N}-1", "verified", c.Lamps, name: "Desk lamp");
        var second = await RawAsync(owner.Id, $"DPP-{c.N}-2", "verified", c.Lamps, name: "Floor lamp");
        await using (var db = api.CreateContext())
        {
            foreach (var product in new[] { first, second })
            {
                db.ProviderListings.Add(new ProviderListing { ProviderUserId = owner.Id, ProductId = product, IsActive = true });
            }

            await db.SaveChangesAsync(Ct);
        }

        (await ListAsync($"/api/dashboard/provider_products/{owner.Id}", token)).Should().Equal(second, first);
        (await ListAsync($"/api/dashboard/provider_products/{owner.Id}?keyword=Desk", token)).Should().Equal(first);
        (await api.SendAsync(HttpMethod.Get, $"{V}/{owner.Id}", token: token)).Body["data"]!["products"]!.AsArray().Select(p => p!["id"]!.GetValue<long>())
            .Should().Equal(first, second);
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/provider_products/1", token: token)).Status.Should().Be(HttpStatusCode.NotFound);
    }
}
