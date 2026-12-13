using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Ewan.Application.Identity;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Auth;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Products;

/// <summary>
/// S-034 behaviour the seed-agnostic goldens cannot reach: the colour/size catalogue filters Laravel never served
/// (decision 2), search's or-condition and history rules, the listing save paths Laravel fails on, and deletes that keep
/// order and rating history (decision 3) while taking cart lines and favourites with them.
/// </summary>
[Trait("Category", "S034")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class ProviderProductEndpointTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string Password = "Secret12!";
    private static int _sequence = 400;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static int Next() => Interlocked.Increment(ref _sequence);

    private sealed record Catalogue(
        int N, long RootCs, long LeafCs, long RootN, long RootC, long LeafC, long C1, long C2, long S1, long S2, long V1, long V2,
        long PA, long[] PAVariants, long PB, long PN1, long PN1Variant, long PN2, long PN2Variant, long PC, long[] PCVariants, long PCImage, long PAImage);

    private async Task<(User User, string Token)> ProviderAsync(params long[] mainCategories)
    {
        var phone = "517" + Next().ToString("D6", CultureInfo.InvariantCulture);
        await using (var db = api.CreateContext())
        {
            var saudi = await db.Countries.FirstAsync(c => c.PhoneCode == "966", Ct);
            var user = new User
            {
                AccountType = AccountTypes.Provider,
                FullName = "Catalog " + phone,
                Email = "c" + phone + "@ewan.test",
                PhoneCode = "966",
                Phone = phone,
                Password = LaravelPasswordHasher.Hash(Password),
                IsActive = true,
                PhoneVerifiedAt = DateTime.UtcNow,
                CountryId = saudi.Id,
                Provider = new Provider { StoreName = "Store " + phone, Email = "s" + phone + "@ewan.test", PhoneCode = "966", Phone = phone, RegisterCompleteStep = 2 },
            };
            db.Users.Add(user);
            await db.SaveChangesAsync(Ct);
            foreach (var category in mainCategories)
            {
                db.ProviderCategories.Add(new ProviderCategory { ProviderUserId = user.Id, CategoryId = category });
            }

            await db.SaveChangesAsync(Ct);
        }

        var (_, body) = await api.PostAsync("/api/provider/login", new JsonObject
        {
            ["phone"] = phone,
            ["password"] = Password,
            ["country_id"] = 1,
            ["device_token"] = "cat-" + phone,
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

    private static Product NewProduct(string name, string desc, DateTime created, long? owner = null, bool arabic = true)
    {
        var product = new Product { Code = name, OwnerProviderUserId = owner, VerificationStatus = "verified", CreatedAt = created };
        if (arabic)
        {
            product.Translations.Add(new ProductTranslation { Locale = "ar", Name = name + " ar", Desc = desc, Slug = name + "-ar" });
        }

        product.Translations.Add(new ProductTranslation { Locale = "en", Name = name, Desc = desc, Slug = name });
        return product;
    }

    private async Task<Catalogue> CatalogueAsync(long? owner = null)
    {
        var n = Next();
        await using var db = api.CreateContext();
        var colors = await db.Colors.OrderBy(c => c.Id).Select(c => c.Id).Take(2).ToListAsync(Ct);
        var sizes = await db.Sizes.OrderBy(s => s.Id).Select(s => s.Id).Take(2).ToListAsync(Ct);
        var values = await db.FeatureValues.OrderBy(v => v.Id).Select(v => v.Id).Take(2).ToListAsync(Ct);

        var rootCs = NewCategory($"Wear{n}", null, true, true);
        var rootN = NewCategory($"Books{n}", null, false, false);
        var rootC = NewCategory($"Gadgets{n}", null, true, false);
        db.Categories.AddRange(rootCs, rootN, rootC);
        await db.SaveChangesAsync(Ct);
        var leafCs = NewCategory($"Shirts{n}", rootCs.Id, true, true);
        var leafC = NewCategory($"Phones{n}", rootC.Id, true, false);
        db.Categories.AddRange(leafCs, leafC);
        await db.SaveChangesAsync(Ct);

        var old = DateTime.UtcNow.AddDays(-10);
        var pA = NewProduct($"Shirt{n}A", "plain", old);
        pA.Variants.Add(new ProductVariant { ColorId = colors[0], SizeId = sizes[0], Features = $"[{values[0]}]", Quantity = 5, Price = 50, CreatedAt = old });
        pA.Variants.Add(new ProductVariant { ColorId = colors[1], SizeId = sizes[1], Features = $"[{values[1]}, {values[0]}]", Quantity = 5, Price = 60, CreatedAt = old });
        var pB = NewProduct($"Shirt{n}B", "plain", old);
        pB.Variants.Add(new ProductVariant { ColorId = colors[1], SizeId = sizes[0], Features = $"[{values[1]}]", Quantity = 5, Price = 70, CreatedAt = DateTime.UtcNow });
        var pN1 = NewProduct($"Book{n}One", $"rare{n}", DateTime.UtcNow, arabic: false);
        pN1.Variants.Add(new ProductVariant { Quantity = 1, Price = 0, CreatedAt = old });
        var pN2 = NewProduct($"Book{n}Two", "plain", old);
        pN2.Variants.Add(new ProductVariant { Quantity = 1, Price = 100, OfferPrice = 90, LimitNum = 2, CreatedAt = old });
        var pC = NewProduct($"Phone{n}C", "plain", old, owner);
        pC.Variants.Add(new ProductVariant { ColorId = colors[0], Quantity = 9, Price = 10, OfferPrice = 0, CreatedAt = old });
        pC.Variants.Add(new ProductVariant { ColorId = colors[1], Quantity = 9, Price = 12, CreatedAt = old });
        db.Products.AddRange(pA, pB, pN1, pN2, pC);
        await db.SaveChangesAsync(Ct);

        var revision = NewProduct($"Book{n}Two edit", "plain", old);
        revision.RevisionOfProductId = pN2.Id;
        revision.VerificationStatus = "pending";
        var paImage = new ProductImage { ProductId = pA.Id, Option = "product", File = $"a{n}.jpg" };
        var variantImage = new ProductImage { ProductId = pA.Id, ProductVariantId = pA.Variants[0].Id, Option = "product_detail", File = $"av{n}.jpg" };
        var pcImage = new ProductImage { ProductId = pC.Id, Option = "product_detail", ProductVariantId = pC.Variants[0].Id, File = $"c{n}.jpg" };
        db.Products.Add(revision);
        db.ProductImages.AddRange(paImage, variantImage, pcImage);
        db.ProductCategories.AddRange(
            new ProductCategory { ProductId = pA.Id, CategoryId = leafCs.Id }, new ProductCategory { ProductId = pB.Id, CategoryId = leafCs.Id },
            new ProductCategory { ProductId = pN1.Id, CategoryId = rootN.Id }, new ProductCategory { ProductId = pN2.Id, CategoryId = rootN.Id },
            new ProductCategory { ProductId = pC.Id, CategoryId = leafC.Id });
        await db.SaveChangesAsync(Ct);
        return new Catalogue(n, rootCs.Id, leafCs.Id, rootN.Id, rootC.Id, leafC.Id, colors[0], colors[1], sizes[0], sizes[1], values[0], values[1],
            pA.Id, [.. pA.Variants.Select(v => v.Id)], pB.Id, pN1.Id, pN1.Variants[0].Id, pN2.Id, pN2.Variants[0].Id, pC.Id, [.. pC.Variants.Select(v => v.Id)], pcImage.Id, paImage.Id);
    }

    private async Task<List<long>> IdsAsync(string path, string? token = null)
    {
        var (status, body) = await api.SendAsync(HttpMethod.Get, path, token: token);
        status.Should().Be(HttpStatusCode.OK, path + " " + body.ToJsonString());
        return [.. body["data"]!.AsArray().Select(p => p!["id"]!.GetValue<long>())];
    }

    [Fact]
    public async Task Catalogue_filters_colour_and_size_categories_and_sorts_the_others()
    {
        var c = await CatalogueAsync();
        var cs = $"/api/provider/category/{c.RootCs}/products";
        (await IdsAsync(cs)).Should().Equal([c.PB, c.PA], (a, b) => a == b, "decision 2: the newest variant first (Laravel answered 500 here)");
        (await IdsAsync(cs + "?sorted=recommended")).Should().BeEquivalentTo([c.PA, c.PB]);
        (await IdsAsync(cs + "?sorted=new_arrival")).Should().Equal(c.PB, c.PA);
        (await IdsAsync($"{cs}?category_id={c.LeafCs}")).Should().HaveCount(2, "category_id narrows to its leaves");
        (await IdsAsync($"{cs}?color_ids[]={c.C1}")).Should().Equal(c.PA);
        (await IdsAsync($"{cs}?color_ids=[{c.C2}]")).Should().Equal(c.PB, c.PA);
        (await IdsAsync($"{cs}?size_ids[k]={c.S2}")).Should().Equal(c.PA);
        (await IdsAsync(cs + "?color_ids=5")).Should().BeEmpty("a JSON value that is not a list selects nothing");
        (await IdsAsync(cs + "?size_ids=nope")).Should().BeEmpty("unreadable JSON selects nothing");
        var features = Uri.EscapeDataString($"[{{\"feature_id\":1,\"value_id\":{c.V1}}},{{\"x\":1}},3,1.5,\"s\",null]");
        (await IdsAsync($"{cs}?features={features}")).Should().Equal([c.PA], (a, b) => a == b, "value ids inside the variant's feature list match");
        (await IdsAsync($"{cs}?features[0][value_id]={c.V2}")).Should().Equal(c.PB, c.PA);

        (await IdsAsync($"/api/provider/category/{c.RootN}/products")).Should().Equal(c.PN2, c.PN1);
        (await IdsAsync($"/api/provider/category/{c.RootN}/products?sorted=new_arrival")).Should().Equal(c.PN1, c.PN2);
        var (_, books) = await api.SendAsync(HttpMethod.Get, $"/api/provider/category/{c.RootN}/products");
        (books["data"]![0]!["has_pending_update"]!.GetValue<bool>(), books["data"]![1]!["name_ar"]!.GetValue<string>()).Should().Be((true, ""));
        (await IdsAsync($"/api/provider/category/{c.RootC}/products")).Should().Equal(c.PC);
        (await api.SendAsync(HttpMethod.Get, "/api/provider/category/abc/products")).Status.Should().Be(HttpStatusCode.NotFound);

        var (_, wear) = await api.SendAsync(HttpMethod.Get, $"/api/provider/category/{c.LeafCs}/filter");
        wear["data"]!["colors"]!.AsArray().Should().NotBeEmpty("a root with sizes lists every colour");
        var (_, gadgets) = await api.SendAsync(HttpMethod.Get, $"/api/provider/category/{c.LeafC}/filter");
        gadgets["data"]!["colors"]!.AsArray().Should().BeEmpty("Laravel gates colours on have_size");
    }

    [Fact]
    public async Task Search_matches_names_in_the_main_category_or_any_description_and_keeps_history()
    {
        var c = await CatalogueAsync();
        long seededChild;
        await using (var db = api.CreateContext())
        {
            seededChild = await db.Categories.Where(x => x.ParentId != null).MinAsync(x => x.Id, Ct);
        }

        // A chosen sub-category row (lower id) shares the table but is not the main category.
        var (_, token) = await ProviderAsync(seededChild, c.RootC);
        (await IdsAsync($"/api/provider/search?name=Phone{c.N}", token)).Should().Equal(c.PC);
        (await IdsAsync($"/api/provider/search?name=rare{c.N}", token)).Should().Equal([c.PN1], (a, b) => a == b, "the description condition is or-ed with everything else");
        (await IdsAsync($"/api/provider/search?name=Book{c.N}&category_id={c.RootN}", token)).Should().BeEquivalentTo([c.PN1, c.PN2]);
        (await IdsAsync("/api/provider/search?name=Phone" + c.N, token)).Should().Equal(c.PC);
        (await IdsAsync("/api/provider/search?name=ab", token)).Should().BeEmpty();
        (await api.SendAsync(HttpMethod.Get, "/api/provider/search?name=" + new string('x', 180), token: token)).Status.Should().Be(HttpStatusCode.OK);
        (await api.SendAsync(HttpMethod.Get, "/api/provider/search", token: token)).Status.Should().Be(HttpStatusCode.OK);

        var (_, history) = await api.SendAsync(HttpMethod.Get, "/api/provider/get_search_history", token: token);
        var mine = history["data"]!.AsArray().Select(s => s!["name"]!.GetValue<string>()).ToList();
        mine.Should().Equal($"Phone{c.N}", $"rare{c.N}", $"Book{c.N}"); // no repeats, nothing under 3 or from 180 characters
        history["popular"]!.AsArray().Should().NotBeEmpty();
        var first = history["data"]![0]!["id"]!.GetValue<long>();
        await api.SendAsync(HttpMethod.Get, $"/api/provider/clear_search_history?search_id={first}", token: token);
        (await api.SendAsync(HttpMethod.Get, "/api/provider/get_search_history", token: token)).Body["data"]!.AsArray().Should().HaveCount(2);
        await api.SendAsync(HttpMethod.Get, "/api/provider/clear_search_history", token: token);
        (await api.SendAsync(HttpMethod.Get, "/api/provider/get_search_history", token: token)).Body["data"]!.AsArray().Should().BeEmpty();

        // Laravel reads ->catgeory / ->id of null for these accounts: 500.
        var (_, leafless) = await ProviderAsync(c.RootN);
        (await api.SendAsync(HttpMethod.Get, "/api/provider/search?name=x", token: leafless)).Status.Should().Be(HttpStatusCode.InternalServerError);
        (await IdsAsync($"/api/provider/search?name=Book{c.N}&category_id={c.RootN}", leafless)).Should().HaveCount(2);
        var (_, none) = await ProviderAsync();
        (await api.SendAsync(HttpMethod.Get, "/api/provider/search?name=x", token: none)).Status.Should().Be(HttpStatusCode.InternalServerError);
        await using (var db = api.CreateContext())
        {
            var gone = NewCategory("Gone" + c.N, null, false, false);
            gone.DeletedAt = DateTime.UtcNow;
            db.Categories.Add(gone);
            await db.SaveChangesAsync(Ct);
            var (_, orphan) = await ProviderAsync(gone.Id);
            (await api.SendAsync(HttpMethod.Get, "/api/provider/search?name=x", token: orphan)).Status.Should().Be(HttpStatusCode.InternalServerError);
        }
    }

    [Fact]
    public async Task Listings_store_update_and_fail_where_laravel_fails()
    {
        var (user, token) = await ProviderAsync();
        var c = await CatalogueAsync(user.Id);
        JsonObject Detail(long variant, object quantity, object price, object? isOffer, object? percentage = null, long? listed = null)
        {
            var d = new JsonObject { ["product_detail_id"] = variant, ["quantity"] = JsonValue.Create(quantity), ["price"] = JsonValue.Create(price), ["is_offer"] = isOffer is null ? null : JsonValue.Create(isOffer) };
            if (percentage is not null)
            {
                d["percentage"] = JsonValue.Create(percentage);
            }

            if (listed is not null)
            {
                d["provider_product_detail_id"] = listed;
            }

            return d;
        }

        (await api.PostAsync("/api/provider/products", new JsonObject(), token)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        var (stored, body) = await api.PostAsync("/api/provider/products", new JsonObject
        {
            ["product_id"] = c.PC,
            ["is_active"] = "1",
            ["ordering"] = 2.5,
            ["product_details"] = new JsonArray(Detail(c.PCVariants[0], 2, 10, 1, 10)),
        }, token);
        stored.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        var listing = body["data"]!["id"]!.GetValue<long>();
        var listed = body["data"]!["product_details"]![0]!["id"]!.GetValue<long>();
        await using (var db = api.CreateContext())
        {
            var row = await db.ProviderListings.Include(l => l.Variants).SingleAsync(l => l.Id == listing, Ct);
            (row.IsActive, row.Ordering, row.Variants.Single().PriceAfter).Should().Be((true, 3, 9m));
        }

        (await api.PostAsync("/api/provider/products", new JsonObject { ["product_id"] = c.PC, ["is_active"] = 0, ["product_details"] = new JsonArray(Detail(c.PCVariants[0], 4, 11, "0")) }, token))
            .Body["data"]!["id"]!.GetValue<long>().Should().Be(listing, "a second store updates the listing and its variant");
        (await api.PostAsync("/api/provider/products", new JsonObject { ["product_id"] = c.PC, ["is_active"] = "1", ["product_details"] = new JsonArray() }, token)).Status.Should().Be(HttpStatusCode.OK);
        (await api.PostAsync("/api/provider/products", new JsonObject { ["product_id"] = c.PN1, ["is_active"] = 1, ["product_details"] = new JsonArray(Detail(c.PN1Variant, 1, 5, 0)) }, token))
            .Status.Should().Be(HttpStatusCode.OK);
        (await api.PostAsync("/api/provider/products", new JsonObject { ["product_id"] = c.PN2, ["is_active"] = 1, ["product_details"] = new JsonArray(Detail(c.PN2Variant, 1, 5, 0)) }, token))
            .Status.Should().Be(HttpStatusCode.OK);
        foreach (var failing in new JsonObject[]
        {
            new() { ["product_id"] = c.PC },
            new() { ["product_id"] = c.PC, ["is_active"] = 1, ["product_details"] = new JsonArray(Detail(c.PCVariants[0], 1, 5, 1)) },
            new() { ["product_id"] = c.PC, ["is_active"] = 1, ["product_details"] = new JsonArray(new JsonObject { ["quantity"] = 1, ["price"] = 5, ["is_offer"] = 0 }) },
        })
        {
            var (status, answer) = await api.PostAsync("/api/provider/products", failing, token);
            (status, answer["status"]!.GetValue<string>()).Should().Be((HttpStatusCode.UnprocessableEntity, "fail"), failing.ToJsonString());
        }

        var path = $"/api/provider/products/{listing}";
        async Task<ProviderListing> RowAsync()
        {
            await using var db = api.CreateContext();
            return await db.ProviderListings.Include(l => l.Variants).SingleAsync(l => l.Id == listing, Ct);
        }

        (await api.SendAsync(HttpMethod.Put, path, new JsonObject { ["ordering"] = "4" }, token)).Status.Should().Be(HttpStatusCode.OK);
        ((await RowAsync()).IsActive, (await RowAsync()).Ordering).Should().Be((true, 4), "an unsent is_active is kept");
        await api.SendAsync(HttpMethod.Put, path, new JsonObject { ["is_active"] = 0, ["ordering"] = 0 }, token);
        ((await RowAsync()).IsActive, (await RowAsync()).Ordering).Should().Be((true, 4), "0 is == null in PHP, so both are kept");
        await api.SendAsync(HttpMethod.Put, path, new JsonObject { ["is_active"] = "0", ["ordering"] = 7 }, token);
        ((await RowAsync()).IsActive, (await RowAsync()).Ordering).Should().Be((false, 7));
        await api.SendAsync(HttpMethod.Put, path, new JsonObject { ["is_active"] = true, ["ordering"] = 1.5, ["product_details"] = new JsonArray() }, token);
        ((await RowAsync()).IsActive, (await RowAsync()).Ordering).Should().Be((true, 2));

        var withProduct = (JsonArray details) => new JsonObject { ["product_id"] = c.PC, ["product_details"] = details };
        (await api.SendAsync(HttpMethod.Put, path, withProduct(new JsonArray(Detail(c.PCVariants[0], 5, 20, 0, listed: listed))), token)).Status.Should().Be(HttpStatusCode.OK);
        (await RowAsync()).Variants.Single(v => v.Id == listed).Price.Should().Be(20);
        (await api.SendAsync(HttpMethod.Put, path, withProduct(new JsonArray(Detail(c.PCVariants[1], 1, 5, 0, listed: listed))), token)).Status.Should().Be(HttpStatusCode.OK);
        (await RowAsync()).Variants.Should().HaveCount(2, "a variant that does not match the listed row is added");
        (await api.SendAsync(HttpMethod.Put, path, withProduct(new JsonArray(Detail(c.PCVariants[0], 6, 21, 0, listed: listed))), token)).Status.Should().Be(HttpStatusCode.OK);
        (await RowAsync()).Variants.Single(v => v.Id == listed).Quantity.Should().Be(6);
        (await api.SendAsync(HttpMethod.Put, path, new JsonObject { ["product_details"] = false }, token)).Status.Should().Be(HttpStatusCode.OK, "false == null: no details");
        foreach (var failing in new[]
        {
            Detail(c.PCVariants[0], 1, 5, 0),
            new JsonObject { ["product_detail_id"] = c.PCVariants[0], ["quantity"] = 1, ["is_offer"] = 0 },
            Detail(c.PCVariants[0], 1, 5, null),
            new JsonObject { ["product_detail_id"] = c.PCVariants[0], ["quantity"] = null, ["price"] = 5, ["is_offer"] = 0 },
            new JsonObject { ["product_detail_id"] = c.PCVariants[0], ["quantity"] = 1, ["price"] = null, ["is_offer"] = 0 },
        })
        {
            var (status, answer) = await api.SendAsync(HttpMethod.Put, path, withProduct(new JsonArray(failing)), token);
            (status, answer["status"]?.GetValue<string>()).Should().Be((HttpStatusCode.UnprocessableEntity, "fail"), failing.ToJsonString());
        }

        (await api.SendAsync(HttpMethod.Put, path, withProduct(new JsonArray(Detail(c.PCVariants[0], 1, 5, 0, listed: 999999999))), token)).Body["errors"].Should().NotBeNull();
        (await api.SendAsync(HttpMethod.Put, path, new JsonObject { ["product_details"] = new JsonArray(Detail(c.PCVariants[0], 1, 5, 0, listed: listed)) }, token))
            .Body["errors"]!["product_details.0.product_detail_id"].Should().NotBeNull("without product_id no variant exists (Laravel's '' parameter)");
        (await api.SendAsync(HttpMethod.Put, "/api/provider/products/abc", new JsonObject(), token)).Status.Should().Be(HttpStatusCode.NotFound);
        var (_, other) = await ProviderAsync();
        (await api.SendAsync(HttpMethod.Put, path, new JsonObject(), other)).Status.Should().Be(HttpStatusCode.NotFound, "updates are scoped to the provider");
        var show = $"/api/provider/products/{c.PC}";
        var (shown, own) = await api.SendAsync(HttpMethod.Get, show, token: token);
        (shown, own["data"]!["id"]!.GetValue<long>()).Should().Be((HttpStatusCode.OK, listing), "Q-02 (QC F214): show takes the product id, answers the own listing");
        (await api.SendAsync(HttpMethod.Get, show, token: other)).Status.Should().Be(HttpStatusCode.NotFound, "and is scoped to the provider");
        (await api.SendAsync(HttpMethod.Get, "/api/provider/products/999999999", token: token)).Status.Should().Be(HttpStatusCode.NotFound);

        (await IdsAsync("/api/provider/products", token)).Should().BeEquivalentTo([c.PC, c.PN1, c.PN2]);
        (await IdsAsync($"/api/provider/products?category_id={c.LeafC}", token)).Should().Equal(c.PC);
        var (_, categories) = await api.SendAsync(HttpMethod.Get, "/api/provider/product_categories", token: token);
        categories["data"]!.AsArray().Select(x => x!["id"]!.GetValue<long>()).Should().BeEquivalentTo([c.LeafC, c.RootN]);
    }

    [Fact]
    public async Task Deletes_take_cart_lines_and_favourites_but_never_history()
    {
        var (user, token) = await ProviderAsync();
        var c = await CatalogueAsync(user.Id);
        async Task<(long Listing, long[] Variants)> ListAsync(long product, params long[] variants)
        {
            var details = new JsonArray([.. variants.Select(v => (JsonNode)new JsonObject { ["product_detail_id"] = v, ["quantity"] = 1, ["price"] = 5, ["is_offer"] = 0 })]);
            var (_, body) = await api.PostAsync("/api/provider/products", new JsonObject { ["product_id"] = product, ["is_active"] = 1, ["product_details"] = details }, token);
            return (body["data"]!["id"]!.GetValue<long>(), [.. body["data"]!["product_details"]!.AsArray().Select(d => d!["id"]!.GetValue<long>())]);
        }

        var (shirt, shirtVariants) = await ListAsync(c.PA, c.PAVariants);
        await using (var db = api.CreateContext())
        {
            db.Carts.Add(new Cart { GuestToken = "cat-" + c.N, Items = { new CartItem { ProviderListingVariantId = shirtVariants[0], Quantity = 1 } } });
            db.Favourites.Add(new Favourite { UserId = user.Id, ProviderListingVariantId = shirtVariants[0] });
            await db.SaveChangesAsync(Ct);
        }

        var (first, firstBody) = await api.SendAsync(HttpMethod.Delete, $"/api/provider/product_detail/{shirtVariants[0]}", token: token);
        first.Should().Be(HttpStatusCode.OK, firstBody.ToJsonString());
        firstBody["data"]!.AsArray().Select(l => l!["id"]!.GetValue<long>()).Should().Equal(shirt);
        await using (var db = api.CreateContext())
        {
            (await db.CartItems.AnyAsync(i => i.ProviderListingVariantId == shirtVariants[0], Ct), await db.Favourites.AnyAsync(f => f.ProviderListingVariantId == shirtVariants[0], Ct))
                .Should().Be((false, false));
        }

        (await api.SendAsync(HttpMethod.Delete, $"/api/provider/product_detail/{shirtVariants[1]}", token: token)).Status.Should().Be(HttpStatusCode.OK);
        await using (var db = api.CreateContext())
        {
            (await db.ProviderListings.AnyAsync(l => l.Id == shirt, Ct)).Should().BeFalse("the last variant takes its listing");
        }

        var (phone, phoneVariants) = await ListAsync(c.PC, c.PCVariants[0]);
        var (book, bookVariants) = await ListAsync(c.PN2, c.PN2Variant);
        var (rated, ratedVariants) = await ListAsync(c.PN1, c.PN1Variant);
        await using (var db = api.CreateContext())
        {
            var order = await db.Orders.OrderBy(o => o.Id).FirstAsync(Ct);
            db.OrderItems.Add(new OrderItem { OrderId = order.Id, ProviderListingVariantId = bookVariants[0], Quantity = 1, Price = 5, MainPrice = 5, TotalPrice = 5 });
            db.Ratings.Add(new Rating { OrderId = order.Id, UserId = order.UserId, ProviderUserId = user.Id, ProviderListingVariantId = ratedVariants[0], Rate = 5 });
            await db.SaveChangesAsync(Ct);
        }

        foreach (var kept in new[] { $"/api/provider/products/{book}", $"/api/provider/products/{rated}", $"/api/provider/product_detail/{bookVariants[0]}" })
        {
            var (status, body) = await api.SendAsync(HttpMethod.Delete, kept, token: token);
            (status, body["message"]!.GetValue<string>()).Should().Be((HttpStatusCode.UnprocessableEntity, "The data was not saved, please try again"), "decision 3: " + kept);
        }

        var (inCategory, list) = await api.SendAsync(HttpMethod.Delete, $"/api/provider/products/{phone}?category_id={c.RootN}", token: token);
        inCategory.Should().Be(HttpStatusCode.OK);
        list["data"]!.AsArray().Select(l => l!["id"]!.GetValue<long>()).Should().BeEquivalentTo([book, rated]);
        (await api.SendAsync(HttpMethod.Delete, $"/api/provider/products/{phone}", token: token)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendAsync(HttpMethod.Delete, "/api/provider/product_detail/abc", token: token)).Status.Should().Be(HttpStatusCode.NotFound);

        var (_, other) = await ProviderAsync();
        var (lone, _) = await api.PostAsync("/api/provider/products", new JsonObject { ["product_id"] = c.PB, ["is_active"] = 1 }, other);
        lone.Should().Be(HttpStatusCode.OK);
        await using (var db = api.CreateContext())
        {
            var bare = await db.ProviderListings.SingleAsync(l => l.ProductId == c.PB && l.ProviderUserId != user.Id && l.Variants.Count == 0, Ct);
            var (status, body) = await api.SendAsync(HttpMethod.Delete, $"/api/provider/products/{bare.Id}", token: other);
            (status, body["data"]!.AsArray().Count).Should().Be((HttpStatusCode.OK, 0), "no listings left: no category, nothing listed");
        }

        (await api.SendAsync(HttpMethod.Delete, $"/api/provider/products/images/{c.PAImage}", token: token)).Status.Should().Be(HttpStatusCode.NotFound, "decision 4: not the provider's product");
        var file = Path.Combine(api.StorageRoot, "public", "images", "products", c.PC.ToString(CultureInfo.InvariantCulture), c.PCVariants[0].ToString(CultureInfo.InvariantCulture), $"c{c.N}.jpg");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, "x", Ct);
        var (deleted, deletedBody) = await api.SendAsync(HttpMethod.Delete, $"/api/provider/products/images/{c.PCImage}", token: token);
        (deleted, deletedBody["messages"]!.GetValue<string>()).Should().Be((HttpStatusCode.OK, "deleted successfully"));
        File.Exists(file).Should().BeFalse();
        long cover;
        await using (var db = api.CreateContext())
        {
            // G-01 (A2): a second photo, since the product's last photo cannot be deleted.
            var image = new ProductImage { ProductId = c.PC, Option = "product", File = $"cover{c.N}.jpg" };
            db.ProductImages.AddRange(image, new ProductImage { ProductId = c.PC, Option = "product", File = $"spare{c.N}.jpg" });
            await db.SaveChangesAsync(Ct);
            cover = image.Id;
        }

        var coverFile = Path.Combine(api.StorageRoot, "public", "images", "products", c.PC.ToString(CultureInfo.InvariantCulture), $"cover{c.N}.jpg");
        await File.WriteAllTextAsync(coverFile, "x", Ct);
        (await api.SendAsync(HttpMethod.Delete, $"/api/provider/products/images/{cover}", token: token)).Status.Should().Be(HttpStatusCode.OK);
        File.Exists(coverFile).Should().BeFalse("a product image sits under the product, not a variant");
    }
}
