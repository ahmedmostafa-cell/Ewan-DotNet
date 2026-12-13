using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Ewan.Application.Identity;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Auth;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Products;

/// <summary>
/// S-035 behaviour the goldens cannot reach (Laravel's recorder sends no files): storing own products with images,
/// in-place updates, V2's pending revisions and their changed fields, deletes that keep order history, and the
/// decisions — own-product scope for keyword, update and delete, offers applied, popular sorts served.
/// </summary>
[Trait("Category", "S035")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class OwnProductEndpointTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string Password = "Secret12!";
    private const string V1 = "/api/provider/own_products";
    private const string V2 = "/api/v2/provider/own_products";
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";
    private static int _sequence = 600;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static int Next() => Interlocked.Increment(ref _sequence);

    private sealed record Categories(int N, long Gadgets, long Lamps, long Books, long Novels);

    private async Task<(User User, string Token)> ProviderAsync()
    {
        var phone = "518" + Next().ToString("D6", CultureInfo.InvariantCulture);
        await using (var db = api.CreateContext())
        {
            var saudi = await db.Countries.FirstAsync(c => c.PhoneCode == "966", Ct);
            db.Users.Add(new User
            {
                AccountType = AccountTypes.Provider,
                FullName = "Own " + phone,
                Email = "o" + phone + "@ewan.test",
                PhoneCode = "966",
                Phone = phone,
                Password = LaravelPasswordHasher.Hash(Password),
                IsActive = true,
                PhoneVerifiedAt = DateTime.UtcNow,
                CountryId = saudi.Id,
                Provider = new Provider { StoreName = "Own store " + phone, Email = "os" + phone + "@ewan.test", PhoneCode = "966", Phone = phone, RegisterCompleteStep = 2 },
            });
            await db.SaveChangesAsync(Ct);
        }

        var (_, body) = await api.PostAsync("/api/provider/login", new JsonObject
        {
            ["phone"] = phone,
            ["password"] = Password,
            ["country_id"] = 1,
            ["device_token"] = "own-" + phone,
            ["type"] = "android",
        });
        var token = (body["data"]?["token"] ?? body["token"])!.GetValue<string>();
        await using var read = api.CreateContext();
        return (await read.Users.SingleAsync(u => u.Phone == phone && u.AccountType == AccountTypes.Provider, Ct), token);
    }

    private static Category NewCategory(string name, long? parent, bool color, bool size) => new()
    {
        ParentId = parent,
        HaveColor = color,
        HaveSize = size,
        IsActive = true,
        ProviderAddProduct = true,
        CreatedAt = DateTime.UtcNow,
        Translations = { new CategoryTranslation { Locale = "ar", Name = name + " ar", Slug = name }, new CategoryTranslation { Locale = "en", Name = name, Slug = name } },
    };

    private async Task<Categories> CategoriesAsync()
    {
        var n = Next();
        await using var db = api.CreateContext();
        var gadgets = NewCategory($"OwnGadgets{n}", null, true, true);
        var books = NewCategory($"OwnBooks{n}", null, false, false);
        db.Categories.AddRange(gadgets, books);
        await db.SaveChangesAsync(Ct);
        var lamps = NewCategory($"OwnLamps{n}", gadgets.Id, true, false);
        var novels = NewCategory($"OwnNovels{n}", books.Id, false, false);
        db.Categories.AddRange(lamps, novels);
        await db.SaveChangesAsync(Ct);
        return new Categories(n, gadgets.Id, lamps.Id, books.Id, novels.Id);
    }

    private static List<(string Name, string Value)> Fields(int n, string name, long category, string? offer = "80", string? code = null)
    {
        var fields = new List<(string Name, string Value)>
        {
            ("ar[name]", $"{name}{n} ar"), ("ar[desc]", $"{name} وصف"), ("en[name]", $"{name}{n}"), ("en[desc]", $"{name} desc"),
            ("price", "100"), ("quantity", "5"), ("limit_num", "2"), ("category_ids[]", category.ToString(CultureInfo.InvariantCulture)),
        };
        if (offer is not null)
        {
            fields.Add(("offer_price", offer));
        }

        if (code is not null)
        {
            fields.Add(("code", code));
        }

        return fields;
    }

    /// <summary>A multipart request (PUT through <c>_method</c>, as the apps send files) with PNGs under <paramref name="files"/>.</summary>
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

    [Fact]
    [Trait("Category", "Q05")]
    public async Task Q05_F415_a_category_closed_to_stores_takes_no_own_product()
    {
        var c = await CategoriesAsync();
        await using (var db = api.CreateContext())
        {
            await db.Categories.Where(x => x.Id == c.Novels).ExecuteUpdateAsync(s => s.SetProperty(x => x.ProviderAddProduct, false), Ct);
        }

        var (_, token) = await ProviderAsync();
        var (status, body) = await FormAsync("POST", V2, Fields(c.N, "Closed", c.Novels), ["images[]"], token);
        status.Should().Be(HttpStatusCode.UnprocessableEntity, "Laravel took any category: " + body.ToJsonString());
        body["errors"]!.AsObject().Select(e => e.Key).Should().Contain("category_ids.0");
        await StoreAsync(c, "Open", token);
    }

    private string ImageFile(long productId, string file) =>
        Path.Combine(api.StorageRoot, "public", "images", "products", productId.ToString(CultureInfo.InvariantCulture), file);

    private static long[] Ids(JsonNode body) => body["data"]!.AsArray().Select(p => p!["id"]!.GetValue<long>()).ToArray();

    private async Task<long[]> ListAsync(string query, string token) => Ids((await api.SendAsync(HttpMethod.Get, query, token: token)).Body);

    private async Task<long> StoreAsync(Categories c, string name, string token, string? offer = "80", string? code = null)
    {
        var (status, body) = await FormAsync("POST", V2, Fields(c.N, name, c.Lamps, offer, code), ["images[]"], token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        return body["data"]!["id"]!.GetValue<long>();
    }

    /// <summary>A product row for the paths the API cannot create (no variant, a missing locale, no listing).</summary>
    private async Task<long> RawProductAsync(long owner, string status, bool variant, bool listing, long category)
    {
        await using var db = api.CreateContext();
        var product = new Product { OwnerProviderUserId = owner, VerificationStatus = status, Code = status == "verified" ? null : $"RAW-{Next()}" };
        product.Translations.Add(new ProductTranslation { Locale = "en", Name = "Raw", Desc = "Raw desc", Slug = "raw" });
        if (variant)
        {
            product.Variants.Add(new ProductVariant { Price = 10, Quantity = 1 });
        }

        db.Products.Add(product);
        await db.SaveChangesAsync(Ct);
        db.ProductCategories.Add(new ProductCategory { ProductId = product.Id, CategoryId = category });
        if (listing)
        {
            var row = new ProviderListing { ProviderUserId = owner, ProductId = product.Id, IsActive = true };
            if (variant)
            {
                row.Variants.Add(new ProviderListingVariant { ProductVariantId = product.Variants[0].Id, Price = 10, Quantity = 1 });
            }

            db.ProviderListings.Add(row);
        }

        await db.SaveChangesAsync(Ct);
        return product.Id;
    }

    [Fact]
    public async Task Store_creates_the_listing_and_images_and_the_lists_filter_own_products_only()
    {
        var c = await CategoriesAsync();
        var (user, token) = await ProviderAsync();
        var (other, _) = await ProviderAsync();

        var (status, body) = await FormAsync("POST", V2, Fields(c.N, "Lamp", c.Lamps, code: $"OWN-{c.N}"), ["images[]", "images[]", "size_guide"], token);
        (status, body["message"]!.GetValue<string>()).Should().Be((HttpStatusCode.OK, "added successfully"));
        var lamp = body["data"]!["id"]!.GetValue<long>();
        body["data"]!["media"]!.AsArray().Should().HaveCount(3);
        body["data"]!["categories"]![0]!["id"]!.GetValue<long>().Should().Be(c.Lamps);
        (status, body) = await FormAsync("POST", V1, Fields(c.N, "Novel", c.Novels, offer: null), ["images[]"], token);
        status.Should().Be(HttpStatusCode.OK);
        var novel = body["data"]!["id"]!.GetValue<long>();

        await using (var db = api.CreateContext())
        {
            var product = await db.Products.Include(p => p.Variants).Include(p => p.Images).SingleAsync(p => p.Id == lamp, Ct);
            (product.OwnerProviderUserId, product.VerificationStatus, product.Code).Should().Be(((long?)user.Id, "pending", $"OWN-{c.N}"));
            var variant = product.Variants.Single();
            (variant.Price, variant.OfferPrice, variant.Quantity, variant.LimitNum).Should().Be((100m, (decimal?)80m, 5, (int?)2));
            var listed = await db.ProviderListingVariants.SingleAsync(v => v.ProductVariantId == variant.Id, Ct);
            (listed.PriceAfter, listed.IsOffer, listed.Percentage, listed.LimitNum).Should().Be(((decimal?)80m, true, (decimal?)20m, (int?)2));
            product.Images.Count(i => i.Option == "size_guide").Should().Be(1);
            product.Images.Should().OnlyContain(i => File.Exists(ImageFile(lamp, i.File)));
            var plain = await db.ProviderListingVariants.SingleAsync(v => db.ProviderListings.Any(l => l.Id == v.ProviderListingId && l.ProductId == novel), Ct);
            (plain.IsOffer, plain.PriceAfter, plain.Percentage).Should().Be((false, (decimal?)null, (decimal?)null));

            // Another provider's product with the same name never shows in this provider's keyword search (decision 1).
            var foreign = new Product { OwnerProviderUserId = other.Id, VerificationStatus = "verified", Code = $"FOREIGN-{c.N}" };
            foreign.Translations.Add(new ProductTranslation { Locale = "en", Name = $"Lamp{c.N} too", Desc = "x", Slug = "x" });
            db.Products.Add(foreign);
            await db.SaveChangesAsync(Ct);
            (await api.SendAsync(HttpMethod.Get, $"{V1}/{foreign.Id}", token: token)).Status.Should().Be(HttpStatusCode.NotFound, "Q-02 (QC F218): show is scoped to the owner");
            db.OrderItems.Add(new OrderItem { OrderId = (await db.Orders.OrderBy(o => o.Id).FirstAsync(Ct)).Id, ProviderListingVariantId = listed.Id, Quantity = 1, Price = 5, MainPrice = 5, TotalPrice = 5 });
            await db.SaveChangesAsync(Ct);
        }

        var (_, list) = await api.SendAsync(HttpMethod.Get, V1, token: token);
        Ids(list).Should().Equal(novel, lamp);
        list["data"]![0]!.AsObject().ContainsKey("is_verified").Should().BeFalse("V1 prints no verification state");
        (await ListAsync($"{V1}?keyword=Lamp{c.N}", token)).Should().Equal(lamp);
        (await ListAsync($"{V1}?code=OWN-{c.N}", token)).Should().Equal(lamp);
        (await ListAsync($"{V1}?category_ids[]={c.Lamps}", token)).Should().Equal(lamp);
        (await ListAsync($"{V1}?category_ids[]=999999", token)).Should().Equal(novel, lamp);
        (await ListAsync($"{V1}?sorted=most_popular", token)).Should().Equal([lamp], (a, b) => a == b, "products never ordered drop out of the popular sorts (decision 7)");
        (await ListAsync($"{V1}?sorted=least_popular", token)).Should().Equal(lamp);

        (_, list) = await api.SendAsync(HttpMethod.Get, V2, token: token);
        var first = list["data"]![1]!;
        (first["is_verified"]!.GetValue<bool>(), first["verification_status"]!.GetValue<string>(), first["is_parent"]!.GetValue<bool>(), first["is_child"]!.GetValue<bool>())
            .Should().Be((false, "pending", true, false));
        first.AsObject().ContainsKey("parent").Should().BeFalse();
        (await ListAsync($"{V2}?verification_status=accepted", token)).Should().BeEmpty();
        (await ListAsync($"{V2}?verification_status=pending", token)).Should().Equal(novel, lamp);
        (await ListAsync($"{V2}?verification_status=refused", token)).Should().BeEmpty();
        (await api.SendAsync(HttpMethod.Get, $"{V2}/999999", token: token)).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Request_checks_refuse_like_laravel_before_validation()
    {
        var c = await CategoriesAsync();
        var (_, token) = await ProviderAsync();
        long feature, value;
        await using (var db = api.CreateContext())
        {
            var row = await db.FeatureValues.OrderBy(v => v.Id).FirstAsync(Ct);
            (feature, value) = (row.FeatureId, row.Id);
        }

        async Task<(HttpStatusCode, string?)> Store(JsonObject body)
        {
            var (status, answer) = await api.PostAsync(V2, body, token);
            return (status, answer["message"]?.GetValue<string>());
        }

        JsonArray Details(JsonObject detail) => [detail];
        (await Store(new JsonObject { ["category_ids"] = new JsonArray(c.Novels), ["product_details"] = Details(new JsonObject { ["media"] = "x", ["color_id"] = 1 }) }))
            .Should().Be((HttpStatusCode.UnprocessableEntity, "You cannot add color to this category"));
        (await Store(new JsonObject { ["category_ids"] = new JsonArray(c.Novels), ["product_details"] = Details(new JsonObject { ["media"] = "x", ["size_id"] = 1 }) }))
            .Should().Be((HttpStatusCode.UnprocessableEntity, "You cannot add size in this category"));
        (await Store(new JsonObject { ["category_ids"] = new JsonArray(c.Lamps, c.Novels) })).Should().Be((HttpStatusCode.UnprocessableEntity, "Make sure that the added categories are in the same main category."));
        (await Store(new JsonObject { ["product_details"] = Details(new JsonObject { ["features"] = new JsonArray(new JsonObject { ["feature_id"] = feature + 1000, ["value_id"] = value }) }) }))
            .Should().Be((HttpStatusCode.UnprocessableEntity, "value not found"));
        (await Store(new JsonObject { ["product_details"] = new JsonArray("x") })).Should().Be((HttpStatusCode.UnprocessableEntity, "image required"));
        (await Store(new JsonObject { ["product_details"] = Details(new JsonObject { ["media"] = "x" }), ["products_image"] = "y" }))
            .Should().Be((HttpStatusCode.UnprocessableEntity, "You must add a picture of the details or the product"));

        var (status, body) = await api.PostAsync(V2, new JsonObject
        {
            ["category_ids"] = new JsonArray(c.Lamps),
            ["product_details"] = Details(new JsonObject { ["media"] = "x", ["color_id"] = 1, ["size_id"] = 1, ["features"] = new JsonArray(new JsonObject { ["feature_id"] = feature, ["value_id"] = value }) }),
        }, token);
        (status, body["errors"]?["images"]).Should().Match<(HttpStatusCode, JsonNode?)>(r => r.Item1 == HttpStatusCode.UnprocessableEntity && r.Item2 != null,
            "a colour in a colour category and a real feature value pass the checks");
        (await api.PostAsync(V2, new JsonObject { ["category_ids"] = new JsonArray() }, token)).Body["errors"]!["category_ids"].Should().NotBeNull("an empty list skips the checks");
        (await api.PostAsync(V2, new JsonObject { ["category_ids"] = "x" }, token)).Status.Should().Be(HttpStatusCode.InternalServerError, "root() of a missing category");
        (await api.PostAsync(V2, new JsonObject { ["category_ids"] = new JsonArray(c.Lamps, 999999) }, token)).Status.Should().Be(HttpStatusCode.NotFound);

        var code = $"DUP-{c.N}";
        await StoreAsync(c, "Dup", token, code: code);
        (await FormAsync("POST", V1, Fields(c.N, "Dup2", c.Lamps, code: code), ["images[]"], token)).Body["errors"]!["code"].Should().NotBeNull("codes are unique");
    }

    [Fact]
    public async Task Updates_apply_in_place_until_the_product_is_verified()
    {
        var c = await CategoriesAsync();
        var (user, token) = await ProviderAsync();
        var (other, otherToken) = await ProviderAsync();
        var lamp = await StoreAsync(c, "Lamp", token, code: $"UPD-{c.N}");

        var (status, body) = await api.SendAsync(HttpMethod.Put, $"{V1}/{lamp}", new JsonObject
        {
            ["en"] = new JsonObject { ["name"] = "Desk lamp" },
            ["code"] = $"UPD2-{c.N}",
            ["price"] = 120,
            ["offer_price"] = 90,
            ["category_ids"] = new JsonArray(c.Gadgets),
        }, token: token);
        (status, body["message"]!.GetValue<string>()).Should().Be((HttpStatusCode.OK, "update successfully"));
        await using (var db = api.CreateContext())
        {
            var product = await db.Products.Include(p => p.Translations).Include(p => p.Variants).SingleAsync(p => p.Id == lamp, Ct);
            (product.Code, product.Translations.Single(t => t.Locale == "en").Name, product.Variants[0].Price, product.Variants[0].OfferPrice)
                .Should().Be(($"UPD2-{c.N}", "Desk lamp", 120m, (decimal?)90m));
            var listed = await db.ProviderListingVariants.SingleAsync(v => v.ProductVariantId == product.Variants[0].Id, Ct);
            (listed.Price, listed.PriceAfter, listed.IsOffer, listed.Percentage).Should().Be((120m, (decimal?)90m, true, (decimal?)25m), "the offer is applied (decision 3)");
            (await db.ProductCategories.Where(pc => pc.ProductId == lamp).Select(pc => pc.CategoryId).ToListAsync(Ct)).Should().Equal(c.Gadgets);
        }

        (status, body) = await FormAsync("PUT", $"{V2}/{lamp}", [("quantity", "7"), ("limit_num", "3")], ["size_guide", "images[]"], token);
        (status, body["message"]!.GetValue<string>(), body["verification_required"]!.GetValue<bool>()).Should().Be((HttpStatusCode.OK, "Changes approved", false));
        string guide;
        await using (var db = api.CreateContext())
        {
            var product = await db.Products.Include(p => p.Variants).Include(p => p.Images).SingleAsync(p => p.Id == lamp, Ct);
            (product.Variants[0].Quantity, product.Variants[0].LimitNum, product.Variants[0].OfferPrice).Should().Be((7, (int?)3, (decimal?)null), "an update without offer_price clears the offer");
            var listed = await db.ProviderListingVariants.SingleAsync(v => v.ProductVariantId == product.Variants[0].Id, Ct);
            (listed.IsOffer, listed.PriceAfter, listed.Percentage, listed.Quantity).Should().Be((false, (decimal?)null, (decimal?)null, 7));
            product.Images.Count(i => i.Option == "product").Should().Be(2);
            guide = product.Images.Single(i => i.Option == "size_guide").File;
        }

        await FormAsync("PUT", $"{V2}/{lamp}", [], ["size_guide"], token);
        File.Exists(ImageFile(lamp, guide)).Should().BeFalse("a new size guide replaces the old one");

        (await api.SendAsync(HttpMethod.Put, $"{V2}/{lamp}", new JsonObject { ["price"] = null }, token: token)).Body["messages"].Should().NotBeNull("a null price fails like Laravel");
        (await api.SendAsync(HttpMethod.Put, $"{V2}/{lamp}", new JsonObject { ["quantity"] = null }, token: token)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await api.SendAsync(HttpMethod.Put, $"{V2}/{lamp}", new JsonObject { ["product_details"] = new JsonArray(new JsonObject()) }, token: token)).Status
            .Should().Be(HttpStatusCode.OK, "an update needs no picture");
        (await api.SendAsync(HttpMethod.Put, $"{V2}/{lamp}", new JsonObject { ["product_details"] = new JsonArray("x"), ["category_ids"] = new JsonArray(c.Lamps) }, token: token)).Status
            .Should().Be(HttpStatusCode.OK);
        (await api.SendAsync(HttpMethod.Put, $"{V2}/{lamp}", new JsonObject(), token: otherToken)).Status.Should().Be(HttpStatusCode.NotFound, "only own products (decision 2)");
        (await api.SendAsync(HttpMethod.Delete, $"{V2}/{lamp}", token: otherToken)).Status.Should().Be(HttpStatusCode.NotFound);

        // A rejected product returns to pending; a missing locale is added; a null code clears it.
        var raw = await RawProductAsync(user.Id, "rejected", variant: true, listing: true, c.Lamps);
        (await api.SendAsync(HttpMethod.Put, $"{V2}/{raw}", new JsonObject { ["ar"] = new JsonObject { ["name"] = "خام", ["desc"] = "وصف" }, ["en"] = new JsonObject { ["desc"] = null }, ["code"] = null }, token: token)).Status.Should().Be(HttpStatusCode.OK);
        var bare = await RawProductAsync(user.Id, "pending", variant: true, listing: false, c.Lamps);
        (await api.SendAsync(HttpMethod.Put, $"{V2}/{bare}", new JsonObject(), token: token)).Status.Should().Be(HttpStatusCode.InternalServerError, "no listing variant to update");
        await using (var db = api.CreateContext())
        {
            var product = await db.Products.Include(p => p.Translations).SingleAsync(p => p.Id == raw, Ct);
            (product.VerificationStatus, product.Code, product.Translations.Single(t => t.Locale == "ar").Name).Should().Be(("pending", (string?)null, "خام"));
        }

        _ = other;
    }

    [Fact]
    public async Task Changes_to_a_verified_product_become_one_pending_revision()
    {
        var c = await CategoriesAsync();
        var (user, token) = await ProviderAsync();
        var lamp = await StoreAsync(c, "Lamp", token, code: $"REV-{c.N}");
        await FormAsync("PUT", $"{V2}/{lamp}", [], ["size_guide"], token);
        await using (var db = api.CreateContext())
        {
            await db.Products.Where(p => p.Id == lamp).ExecuteUpdateAsync(s => s.SetProperty(p => p.VerificationStatus, "verified"), Ct);
            await db.ProductVariants.Where(v => v.ProductId == lamp).ExecuteUpdateAsync(s => s.SetProperty(v => v.LimitNum, (int?)null), Ct);
            var variant = await db.ProductVariants.SingleAsync(v => v.ProductId == lamp, Ct);
            db.ProductImages.Add(new ProductImage { ProductId = lamp, ProductVariantId = variant.Id, Option = "product_detail", File = "variant.png" });
            await db.SaveChangesAsync(Ct);
        }

        // Unchanged values (texts compared trimmed) are no change: edited in place.
        var (status, body) = await api.SendAsync(HttpMethod.Put, $"{V2}/{lamp}", new JsonObject
        {
            ["en"] = new JsonObject { ["name"] = $" Lamp{c.N} ", ["desc"] = "Lamp desc" },
            ["price"] = 100,
            ["offer_price"] = null,
            ["limit_num"] = null,
            ["code"] = $"REV-{c.N}",
            ["category_ids"] = new JsonArray(c.Lamps),
        }, token: token);
        (status, body["verification_required"]!.GetValue<bool>()).Should().Be((HttpStatusCode.OK, false));

        (status, body) = await api.SendAsync(HttpMethod.Put, $"{V2}/{lamp}", new JsonObject
        {
            ["en"] = new JsonObject { ["name"] = "Floor lamp" },
            ["code"] = $"REV2-{c.N}",
            ["is_active"] = 0,
            ["price"] = 150,
            ["offer_price"] = 120,
            ["percentage"] = 5,
            ["quantity"] = 9,
            ["limit_num"] = 4,
            ["category_ids"] = new JsonArray(c.Gadgets),
        }, token: token);
        (status, body["message"]!.GetValue<string>(), body["verification_required"]!.GetValue<bool>())
            .Should().Be((HttpStatusCode.OK, "Changes submitted for verification", true));
        body["changed_fields"]!.ToJsonString().Should().Be(
            """{"basic_info":{"label":"Basic Information","fields":["en.name","code","is_active"]},"pricing":{"label":"Pricing Information","fields":["price","offer_price","percentage"]},"inventory":{"label":"Inventory Management","fields":["quantity","limit_num"]},"categorization":{"label":"Category Assignment","fields":["category_ids"]}}""");
        var revision = body["data"]!["id"]!.GetValue<long>();
        revision.Should().NotBe(lamp);
        await using (var db = api.CreateContext())
        {
            var copy = await db.Products.Include(p => p.Translations).Include(p => p.Variants).Include(p => p.Images).SingleAsync(p => p.Id == revision, Ct);
            (copy.RevisionOfProductId, copy.VerificationStatus, copy.Code, copy.Translations.Single(t => t.Locale == "en").Name, copy.Translations.Single(t => t.Locale == "ar").Name)
                .Should().Be(((long?)lamp, "pending", $"REV2-{c.N}", "Floor lamp", $"Lamp{c.N} ar"));
            (copy.Variants[0].Price, copy.Variants[0].OfferPrice, copy.Variants[0].Quantity, copy.Variants[0].LimitNum).Should().Be((150m, (decimal?)120m, 9, (int?)4));
            var listed = await db.ProviderListingVariants.SingleAsync(v => v.ProductVariantId == copy.Variants[0].Id, Ct);
            (listed.Price, listed.PriceAfter, listed.IsOffer, listed.Percentage).Should().Be((150m, (decimal?)120m, true, (decimal?)20m));
            copy.Images.Should().HaveCount(2).And.OnlyContain(i => File.Exists(ImageFile(revision, i.File)), "the original's images are copied");
            (await db.ProductCategories.Where(pc => pc.ProductId == revision).Select(pc => pc.CategoryId).ToListAsync(Ct)).Should().Equal(c.Gadgets);
            (await db.Products.Include(p => p.Variants).SingleAsync(p => p.Id == lamp, Ct)).Variants[0].Price.Should().Be(100m, "the original waits for review");
        }

        var (pending, pendingBody) = await api.SendAsync(HttpMethod.Put, $"{V2}/{lamp}", new JsonObject { ["price"] = 1 }, token: token);
        (pending, pendingBody.ToJsonString()).Should().Be((HttpStatusCode.UnprocessableEntity,
            """{"status":"error","data":null,"message":"This product has pending changes that need to be reviewed first. Please wait for the pending changes to be approved or rejected before making new updates.","has_pending_update":true,"requires_action":false}"""));
        var (_, list) = await api.SendAsync(HttpMethod.Get, V2, token: token);
        list["data"]![0]!["pending_child_id"]!.GetValue<long>().Should().Be(revision);
        (_, list) = await api.SendAsync(HttpMethod.Get, $"{V2}?verification_status=pending", token: token);
        var child = list["data"]!.AsArray().Single(p => p!["id"]!.GetValue<long>() == revision)!;
        (child["is_child"]!.GetValue<bool>(), child["parent"]!["id"]!.GetValue<long>(), child["parent"]!["verification_status"]!.GetValue<string>()).Should().Be((true, lamp, "verified"));
        (await api.SendAsync(HttpMethod.Put, $"{V2}/{revision}", new JsonObject { ["quantity"] = 3 }, token: token)).Body["verification_required"]!.GetValue<bool>()
            .Should().BeFalse("a revision is edited in place");

        // A sent size guide replaces the copied one; a null offer and code keep and clear like Laravel; V1 answers its own envelope.
        await using (var db = api.CreateContext())
        {
            await db.Products.Where(p => p.Id == revision).ExecuteUpdateAsync(s => s.SetProperty(p => p.VerificationStatus, "rejected"), Ct);
            await db.ProductVariants.Where(v => v.ProductId == lamp).ExecuteUpdateAsync(s => s.SetProperty(v => v.LimitNum, 2), Ct);
            await db.ProviderListingVariants.Where(v => db.ProviderListings.Any(l => l.Id == v.ProviderListingId && l.ProductId == lamp))
                .ExecuteUpdateAsync(s => s.SetProperty(v => v.IsOffer, true).SetProperty(v => v.PriceAfter, 50m).SetProperty(v => v.Percentage, 50m), Ct);
        }

        (status, body) = await FormAsync("PUT", $"{V1}/{lamp}", [("price", "130"), ("offer_price", ""), ("limit_num", "2")], ["size_guide"], token);
        (status, body["message"]!.GetValue<string>()).Should().Be((HttpStatusCode.OK, "update successfully"));
        var second = body["data"]!["id"]!.GetValue<long>();
        await using (var db = api.CreateContext())
        {
            var copy = await db.Products.Include(p => p.Variants).Include(p => p.Images).SingleAsync(p => p.Id == second, Ct);
            (copy.Code, copy.Variants[0].OfferPrice, copy.Images.Count(i => i.Option == "size_guide"), copy.Images.Count(i => i.Option == "product")).Should().Be(($"REV-{c.N}", (decimal?)null, 1, 1), "an unsent (null) offer keeps the original's, which the earlier in-place update cleared");
            var listed = await db.ProviderListingVariants.SingleAsync(v => v.ProductVariantId == copy.Variants[0].Id, Ct);
            (listed.IsOffer, listed.PriceAfter, listed.Percentage, listed.Price).Should().Be((false, (decimal?)null, (decimal?)null, 130m));
            await db.Products.Where(p => p.Id == second).ExecuteUpdateAsync(s => s.SetProperty(p => p.VerificationStatus, "rejected"), Ct);
        }

        (status, body) = await FormAsync("PUT", $"{V2}/{lamp}", [("code", "")], ["images[]"], token);
        var third = body["data"]!["id"]!.GetValue<long>();
        await using (var db = api.CreateContext())
        {
            var copy = await db.Products.Include(p => p.Variants).Include(p => p.Images).SingleAsync(p => p.Id == third, Ct);
            (copy.Code, copy.Images.Count(i => i.Option == "product"), copy.Images.Count(i => i.Option == "size_guide")).Should().Be(($"REV-{c.N}", 2, 1),
                "a null code keeps the original's; G-01 (A1): the sent image joins the copies of the original's image and size guide");
            var listed = await db.ProviderListingVariants.SingleAsync(v => v.ProductVariantId == copy.Variants[0].Id, Ct);
            (listed.IsOffer, listed.PriceAfter, listed.Percentage).Should().Be((true, (decimal?)50m, (decimal?)50m), "an unsent offer is copied");
        }

        // Products without a variant, a listing variant or a listing still revise.
        var noVariant = await RawProductAsync(user.Id, "verified", variant: false, listing: true, c.Lamps);
        var noListing = await RawProductAsync(user.Id, "verified", variant: false, listing: false, c.Lamps);
        (status, body) = await api.SendAsync(HttpMethod.Put, $"{V2}/{noVariant}", new JsonObject
        {
            ["ar"] = new JsonObject { ["name"] = "جديد", ["desc"] = "وصف جديد" },
            ["price"] = 5,
            ["code"] = null,
        }, token: token);
        (status, body["changed_fields"]!.ToJsonString()).Should().Be((HttpStatusCode.OK, """{"basic_info":{"label":"Basic Information","fields":["ar.name","ar.desc"]}}"""));
        (status, body) = await api.SendAsync(HttpMethod.Put, $"{V2}/{noListing}", new JsonObject { ["price"] = 5, ["category_ids"] = new JsonArray(c.Gadgets) }, token: token);
        (status, body["changed_fields"]!.ToJsonString()).Should().Be((HttpStatusCode.OK, """{"categorization":{"label":"Category Assignment","fields":["category_ids"]}}"""),
            "a product without a variant has no price to compare");
    }

    [Fact]
    public async Task Delete_soft_deletes_and_keeps_listings_with_history()
    {
        var c = await CategoriesAsync();
        var (user, token) = await ProviderAsync();
        var lamp = await StoreAsync(c, "Lamp", token);
        await FormAsync("PUT", $"{V2}/{lamp}", [], ["size_guide"], token);
        var sold = await StoreAsync(c, "Sold", token);
        string image;
        await using (var db = api.CreateContext())
        {
            image = (await db.ProductImages.FirstAsync(i => i.ProductId == lamp, Ct)).File;
            var lampProductVariant = await db.ProductVariants.SingleAsync(v => v.ProductId == lamp, Ct);
            db.ProductImages.Add(new ProductImage { ProductId = lamp, ProductVariantId = lampProductVariant.Id, Option = "product_detail", File = "variant.png" });
            var lampVariant = await db.ProviderListingVariants.SingleAsync(v => db.ProviderListings.Any(l => l.Id == v.ProviderListingId && l.ProductId == lamp), Ct);
            var soldVariant = await db.ProviderListingVariants.SingleAsync(v => db.ProviderListings.Any(l => l.Id == v.ProviderListingId && l.ProductId == sold), Ct);
            db.Carts.Add(new Cart { GuestToken = "own-" + c.N, Items = { new CartItem { ProviderListingVariantId = lampVariant.Id, Quantity = 1 } } });
            db.Favourites.Add(new Favourite { UserId = user.Id, ProviderListingVariantId = lampVariant.Id });
            db.OrderItems.Add(new OrderItem { OrderId = (await db.Orders.OrderBy(o => o.Id).FirstAsync(Ct)).Id, ProviderListingVariantId = soldVariant.Id, Quantity = 1, Price = 5, MainPrice = 5, TotalPrice = 5 });
            var revision = new Product { OwnerProviderUserId = user.Id, RevisionOfProductId = lamp, VerificationStatus = "pending" };
            db.Products.Add(revision);
            await db.SaveChangesAsync(Ct);
        }

        var (status, body) = await api.SendAsync(HttpMethod.Delete, $"{V1}/{lamp}", token: token);
        (status, body.ToJsonString()).Should().Be((HttpStatusCode.OK, """{"data":null,"status":"success","message":"deleted successfully"}"""));
        (await api.SendAsync(HttpMethod.Delete, $"{V2}/{sold}", token: token)).Status.Should().Be(HttpStatusCode.OK);
        await using (var db = api.CreateContext())
        {
            (await db.Products.IgnoreQueryFilters().Where(p => p.Id == lamp || p.RevisionOfProductId == lamp).AllAsync(p => p.DeletedAt != null, Ct)).Should().BeTrue();
            (await db.ProviderListings.AnyAsync(l => l.ProductId == lamp, Ct)).Should().BeFalse();
            (await db.CartItems.AnyAsync(i => db.Carts.Any(k => k.Id == i.CartId && k.GuestToken == "own-" + c.N), Ct)).Should().BeFalse();
            (await db.Favourites.AnyAsync(f => f.UserId == user.Id, Ct)).Should().BeFalse();
            (await db.ProductImages.Where(i => i.ProductId == lamp).Select(i => i.Option).ToListAsync(Ct)).Should().Equal(["product_detail"], (a, b) => a == b,
                "product images and the size guide go (ProductObserver::deleted)");
            (await db.ProviderListings.SingleAsync(l => l.ProductId == sold, Ct)).IsActive.Should().BeFalse("an ordered listing is kept, inactive (decision 4)");
        }

        File.Exists(ImageFile(lamp, image)).Should().BeFalse();
        (await ListAsync(V1, token)).Should().BeEmpty();
    }

    /// <summary>G-05 decision 3 (D16): <c>sorted=old_to_new</c> lists the oldest first, ties by id ascending (Laravel ignored it).</summary>
    [Fact]
    [Trait("Category", "G05")]
    public async Task G05_D16_old_to_new_lists_own_products_oldest_first_in_both_versions()
    {
        var c = await CategoriesAsync();
        var (_, token) = await ProviderAsync();
        var (a, b, oldest) = (await StoreAsync(c, "Older", token), await StoreAsync(c, "Twin", token), await StoreAsync(c, "Oldest", token));
        await api.SqlAsync($"UPDATE products SET created_at = '2026-01-02 10:00:00' WHERE id IN ({a}, {b})");
        await api.SqlAsync($"UPDATE products SET created_at = '2026-01-01 10:00:00' WHERE id = {oldest}");

        foreach (var list in new[] { V1, V2 })
        {
            (await ListAsync($"{list}?sorted=old_to_new", token)).Should().Equal([oldest, a, b], list + ": oldest first, the same date by id ascending");
            (await ListAsync(list, token)).Should().Equal([b, a, oldest], list + ": newest first without a sort");
            (await ListAsync($"{list}?sorted=new_arrival", token)).Should().Equal([b, a, oldest], list + ": other values keep the newest first");
            (await ListAsync($"{list}?sorted=most_popular", token)).Should().BeEmpty(list + ": the popular sorts are unchanged (never ordered)");
            (await ListAsync($"{list}?sorted=least_popular", token)).Should().BeEmpty(list + ": the popular sorts are unchanged (never ordered)");
            (await ListAsync($"{list}?sorted=old_to_new&page=2", token)).Should().BeEmpty(list + ": paging still applies");
        }
    }
}
