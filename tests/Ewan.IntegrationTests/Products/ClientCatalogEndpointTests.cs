using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Ewan.Application.Identity;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Auth;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Products;

/// <summary>
/// S-039 behaviour the seed-agnostic golden cannot reach: the home slider picks, filters and sorts of the category
/// products, the product page's reviews/favourites/features, the search rules and the guest history (decisions 1–8).
/// </summary>
[Trait("Category", "S039")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class ClientCatalogEndpointTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string Password = "Secret12!";
    private static int _sequence = 700;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static int Next() => Interlocked.Increment(ref _sequence);

    private sealed record Shop(int N, long User, string Token, long Root, long Leaf, long SizeRoot, long SizeLeaf, long Product, long Variant, long Listing,
        long ListingVariant, long Plain, long PlainListing, long PlainListingVariant);

    private async Task<(User User, string Token)> ProviderAsync(params long[] categories)
    {
        var phone = "518" + Next().ToString("D6", CultureInfo.InvariantCulture) + Random.Shared.Next(0, 9).ToString(CultureInfo.InvariantCulture);
        phone = phone[..9];
        await using (var db = api.CreateContext())
        {
            var saudi = await db.Countries.FirstAsync(c => c.PhoneCode == "966", Ct);
            var city = await db.Cities.OrderBy(c => c.Id).FirstAsync(Ct);
            var district = await db.Districts.OrderBy(d => d.Id).FirstAsync(Ct);
            var user = new User
            {
                AccountType = AccountTypes.Provider,
                FullName = "Client " + phone,
                Email = "cc" + phone + "@ewan.test",
                PhoneCode = "966",
                Phone = phone,
                Password = LaravelPasswordHasher.Hash(Password),
                IsActive = true,
                PhoneVerifiedAt = DateTime.UtcNow,
                CountryId = saudi.Id,
                AvatarFile = "me.jpg",
                Provider = new Provider
                {
                    StoreName = "Shop " + phone,
                    Email = "sh" + phone + "@ewan.test",
                    PhoneCode = "966",
                    Phone = phone,
                    RegisterCompleteStep = 2,
                    CountryId = saudi.Id,
                    CityId = city.Id,
                    DistrictId = district.Id,
                    ImageFile = "shop.jpg",
                    IsOpen = false,
                },
            };
            db.Users.Add(user);
            await db.SaveChangesAsync(Ct);
            db.ProviderCategories.AddRange(categories.Select(c => new ProviderCategory { ProviderUserId = user.Id, CategoryId = c }));
            await db.SaveChangesAsync(Ct);
        }

        var (_, body) = await api.PostAsync("/api/provider/login", new JsonObject
        {
            ["phone"] = phone,
            ["password"] = Password,
            ["country_id"] = 1,
            ["device_token"] = "cl-" + phone,
            ["type"] = "android",
        });
        var token = (body["data"]?["token"] ?? body["token"])!.GetValue<string>();
        await using var read = api.CreateContext();
        return (await read.Users.SingleAsync(u => u.Phone == phone && u.AccountType == AccountTypes.Provider, Ct), token);
    }

    private static Category NewCategory(string name, long? parent, bool color, bool size, int ordering = 0) => new()
    {
        ParentId = parent,
        HaveColor = color,
        HaveSize = size,
        IsActive = true,
        ProviderAddProduct = true,
        Ordering = ordering,
        CreatedAt = DateTime.UtcNow,
        Translations = { new CategoryTranslation { Locale = "ar", Name = name + " ar", Slug = name }, new CategoryTranslation { Locale = "en", Name = name, Slug = name } },
    };

    private static Product NewProduct(string name, string desc, long? owner, string status = "verified") => new()
    {
        Code = name,
        OwnerProviderUserId = owner,
        VerificationStatus = status,
        CreatedAt = DateTime.UtcNow,
        Translations = { new ProductTranslation { Locale = "ar", Name = name + " ar", Desc = desc, Slug = name + "-ar" }, new ProductTranslation { Locale = "en", Name = name, Desc = desc, Slug = name } },
    };

    /// <summary>A colour root with a leaf, a size root with a leaf, a featured product and a plain one, both listed by one shop.</summary>
    private async Task<Shop> ShopAsync()
    {
        var n = Next();
        long root, leaf, sizeRoot, sizeLeaf;
        await using (var db = api.CreateContext())
        {
            var r = NewCategory($"Cl{n}", null, true, false);
            var sr = NewCategory($"Sz{n}", null, false, true);
            db.Categories.AddRange(r, sr);
            await db.SaveChangesAsync(Ct);
            var l = NewCategory($"ClLeaf{n}", r.Id, true, false);
            var sl = NewCategory($"SzLeaf{n}", sr.Id, false, true);
            db.Categories.AddRange(l, sl);
            await db.SaveChangesAsync(Ct);
            (root, leaf, sizeRoot, sizeLeaf) = (r.Id, l.Id, sr.Id, sl.Id);
        }

        var (user, token) = await ProviderAsync(root, leaf);
        await using var write = api.CreateContext();
        var color = await write.Colors.OrderBy(c => c.Id).Select(c => c.Id).FirstAsync(Ct);
        var size = await write.Sizes.OrderBy(s => s.Id).Select(s => s.Id).FirstAsync(Ct);
        var value = await write.FeatureValues.OrderBy(v => v.Id).FirstAsync(Ct);
        var product = NewProduct($"Featured{n}", $"glossy{n}", user.Id);
        product.Variants.Add(new ProductVariant
        {
            ColorId = color,
            SizeId = size,
            Quantity = 3,
            Price = 40,
            CreatedAt = DateTime.UtcNow,
            Features = $"[{{\"feature_id\":\"{value.FeatureId}\",\"value_id\":{value.Id}}}, 7, {{\"feature_id\":999999}}, {{\"feature_id\":[1],\"value_id\":\"x\"}}]",
        });
        var plain = NewProduct($"Plain{n}", "flat", user.Id);
        plain.Variants.Add(new ProductVariant { Quantity = 1, Price = 900, CreatedAt = DateTime.UtcNow });
        plain.Variants.Add(new ProductVariant { Quantity = 0, Price = 900, Features = "oops", CreatedAt = DateTime.UtcNow });
        write.Products.AddRange(product, plain);
        await write.SaveChangesAsync(Ct);
        write.ProductCategories.AddRange(new ProductCategory { ProductId = product.Id, CategoryId = leaf }, new ProductCategory { ProductId = plain.Id, CategoryId = leaf },
            new ProductCategory { ProductId = plain.Id, CategoryId = sizeLeaf });
        write.ProductImages.AddRange(
            new ProductImage { ProductId = product.Id, Option = "product", File = $"f{n}.jpg" },
            new ProductImage { ProductId = product.Id, ProductVariantId = product.Variants[0].Id, Option = "product_detail", File = $"fv{n}.jpg" });
        var listing = new ProviderListing
        {
            ProviderUserId = user.Id,
            ProductId = product.Id,
            Variants = { new ProviderListingVariant { ProductVariantId = product.Variants[0].Id, Quantity = 3, Price = 40, IsOffer = true, Percentage = 25, PriceAfter = 30, RateAvg = 4 } },
        };
        var plainListing = new ProviderListing
        {
            ProviderUserId = user.Id,
            ProductId = plain.Id,
            Variants = { new ProviderListingVariant { ProductVariantId = plain.Variants[0].Id, Quantity = 1, Price = 900 } },
        };
        write.ProviderListings.AddRange(listing, plainListing);
        await write.SaveChangesAsync(Ct);
        return new Shop(n, user.Id, token, root, leaf, sizeRoot, sizeLeaf, product.Id, product.Variants[0].Id, listing.Id, listing.Variants[0].Id,
            plain.Id, plainListing.Id, plainListing.Variants[0].Id);
    }

    /// <summary>A soft-deleted user: rows may still point at it, Laravel's relations read null.</summary>
    private async Task<long> GoneUserAsync()
    {
        await using var db = api.CreateContext();
        var phone = "519" + Next().ToString("D6", CultureInfo.InvariantCulture);
        var user = new User { FullName = "Gone", PhoneCode = "966", Phone = phone, DeletedAt = DateTime.UtcNow };
        db.Users.Add(user);
        await db.SaveChangesAsync(Ct);
        return user.Id;
    }

    private async Task<JsonNode> OkAsync(string path, string? token = null, string locale = "en")
    {
        var (status, body) = await api.SendAsync(HttpMethod.Get, path, token: token, locale: locale);
        status.Should().Be(HttpStatusCode.OK, path + " " + body.ToJsonString());
        return body;
    }

    private static List<long> Ids(JsonNode body) => [.. body["data"]!.AsArray().Select(p => p!["id"]!.GetValue<long>())];

    [Fact]
    public async Task Home_picks_three_sliders_and_lists_the_rest()
    {
        var s = await ShopAsync();
        var goneUser = await GoneUserAsync();
        long[] ids;
        await using (var db = api.CreateContext())
        {
            await db.Sliders.ExecuteUpdateAsync(x => x.SetProperty(y => y.IsActive, false), Ct);
            var gone = NewCategory($"Gone{s.N}", null, false, false);
            db.Categories.Add(gone);
            await db.SaveChangesAsync(Ct);
            gone.DeletedAt = DateTime.UtcNow;
            var sliders = new[]
            {
                new Slider { Ordering = 1, CategoryId = s.Leaf, ProviderUserId = s.User, Translations = { new SliderTranslation { Locale = "en", Title = "One", ImageFile = "one.jpg" } } },
                new Slider { Ordering = 2, CategoryId = gone.Id, Translations = { new SliderTranslation { Locale = "ar", Title = "Two" } } },
                new Slider { Ordering = 3, ProviderUserId = goneUser },
                new Slider { Ordering = 4, Translations = { new SliderTranslation { Locale = "en", Title = "Four" } } },
            };
            db.Sliders.AddRange(sliders);
            await db.SaveChangesAsync(Ct);
            ids = [.. sliders.Select(x => x.Id)];
        }

        var data = (await OkAsync("/api/client/home"))["data"]!.AsArray();
        data.Select(d => d!["type"]!.GetValue<string>()).Should().Equal("sliders", "sub_category", "slider", "products", "slider");
        Ids(data[0]!).Should().Equal(ids[0], ids[3]);
        var first = data[0]!["data"]![0]!;
        (first["name"]!.GetValue<string>(), first["image"]!.GetValue<string>(), first["category_id"]!.GetValue<long>(), first["provider"]!["user_id"]!.GetValue<long>())
            .Should().Be(("One", "http://ewan.test/storage/images/sliders/one.jpg", s.Leaf, s.User));
        var second = data[2]!["data"]!;
        (second["id"]!.GetValue<long>(), second["name"], second["category_id"], second["image"]!.GetValue<string>())
            .Should().Be((ids[1], (JsonNode?)null, (JsonNode?)null, "http://ewan.test/dashboardAssets/global/images/cover/consult-cover2.jpg"));
        (data[4]!["data"]!["id"]!.GetValue<long>(), data[4]!["data"]!["provider"]).Should().Be((ids[2], (JsonNode?)null));
        data[3]!["text"]!.GetValue<string>().Should().NotBeEmpty();

        await using (var db = api.CreateContext())
        {
            await db.Sliders.Where(x => x.Id != ids[0] && x.Id != ids[1]).ExecuteUpdateAsync(x => x.SetProperty(y => y.IsActive, false), Ct);
        }

        var two = (await OkAsync("/api/client/home"))["data"]!.AsArray();
        (two[0]!["data"]!.AsArray().Count, two[2]!["data"]!["id"]!.GetValue<long>(), two[4]!["data"]).Should().Be((0, ids[1], (JsonNode?)null),
            "fewer than three sliders: Laravel's not-in-null leaves the list empty");
        await using (var db = api.CreateContext())
        {
            await db.Sliders.ExecuteUpdateAsync(x => x.SetProperty(y => y.IsActive, false), Ct);
        }

        var none = (await OkAsync("/api/client/home"))["data"]!.AsArray();
        (none[2]!["data"], none[4]!["data"]).Should().Be(((JsonNode?)null, (JsonNode?)null));
    }

    [Fact]
    [Trait("Category", "Q06")]
    public async Task Stores_and_store_details_list_categories_and_owned_products()
    {
        var s = await ShopAsync();
        await using (var db = api.CreateContext())
        {
            var store = await db.Providers.SingleAsync(p => p.UserId == s.User, Ct);
            var other = await db.Cities.Where(c => c.Id != store.CityId).Select(c => c.Id).FirstAsync(Ct);
            Ids(await OkAsync($"/api/client/providers?city_id={other}")).Should().NotContain(store.Id);
            Ids(await OkAsync($"/api/client/providers?city_id={store.CityId}")).Should().Contain(store.Id);
        }

        long client;
        await using (var db = api.CreateContext())
        {
            var order = await db.Orders.OrderBy(o => o.Id).FirstAsync(Ct);
            client = order.UserId;
            var title = await db.RateTitles.OrderBy(t => t.Id).Select(t => t.Id).FirstAsync(Ct);
            var gone = new User { FullName = "Gone", PhoneCode = "966", Phone = "51" + s.N.ToString("D7", CultureInfo.InvariantCulture), DeletedAt = DateTime.UtcNow };
            db.Users.Add(gone);
            await db.SaveChangesAsync(Ct);
            db.Ratings.AddRange(
                new Rating { OrderId = order.Id, UserId = order.UserId, ProviderUserId = s.User, ProviderListingVariantId = s.ListingVariant, Rate = 5, RateTitleId = title, Emoji = 2, Review = "nice", Images = { new RatingImage { File = "r1.jpg" }, new RatingImage { File = "r2.jpg" } } },
                new Rating { OrderId = order.Id, UserId = gone.Id, ProviderUserId = s.User, ProviderListingVariantId = s.ListingVariant, Rate = 3 });
            db.Favourites.AddRange(new Favourite { UserId = s.User, ProviderListingVariantId = s.ListingVariant }, new Favourite { GuestToken = $"g{s.N}", ProviderListingVariantId = s.PlainListingVariant });
            await db.SaveChangesAsync(Ct);
        }

        await using (var db = api.CreateContext())
        {
            db.Categories.Add(NewCategory($"Under{s.N}", s.Leaf, true, false));
            await db.SaveChangesAsync(Ct);
        }

        var details = (await OkAsync($"/api/client/providers/{s.User}", s.Token))["data"]!;
        string? storeName;
        await using (var db = api.CreateContext())
        {
            storeName = await db.Providers.Where(p => p.UserId == s.User).Select(p => p.StoreName).SingleAsync(Ct);
        }

        // Q-06 (QC F128): the store's own id and name (Laravel printed user_id 0 and store_name null).
        (details["id"]!.GetValue<long>(), details["user_id"]!.GetValue<long>(), details["store_name"]?.GetValue<string>(), details["image"]!.GetValue<string>())
            .Should().Be((s.User, s.User, storeName, "http://ewan.test/storage/images/user/me.jpg"));
        storeName.Should().NotBeNullOrEmpty();
        var category = details["categories"]![0]!;
        (category["id"]!.GetValue<long>(), category["count_of_children"]!.GetValue<long>(), category["sub_categories"]![0]!["id"]!.GetValue<long>(),
            category["sub_categories"]![0]!["sub_categories"]!.AsArray().Count).Should().Be((s.Root, 1, s.Leaf, 1));
        var products = details["products"]!.AsArray();
        products.Select(p => p!["id"]!.GetValue<long>()).Should().Equal(s.Product, s.Plain);
        var featured = products[0]!["product_details"]![0]!;
        (featured["is_fav"]!.GetValue<bool>(), featured["num_of_reviews"]!.GetValue<long>(), featured["size"]!["id"], featured["features"]!.AsArray().Count)
            .Should().Match<(bool, long, JsonNode?, int)>(x => x.Item1 && x.Item2 == 2 && x.Item3 != null && x.Item4 == 3);
        featured["features"]![0]!["value"]!["id"].Should().NotBeNull();
        (featured["features"]![1]!["feature"], featured["features"]![1]!["value"]).Should().Be(((JsonNode?)null, (JsonNode?)null));
        var reviews = featured["reviews"]!.AsArray();
        var rated = reviews.Single(r => r!["user"] is not null)!;
        (rated["rate_title"]!["title"], rated["images"]![1]!["url"]!.GetValue<string>()).Should()
            .Match<(JsonNode?, string)>(x => x.Item1 != null && x.Item2 == "http://ewan.test/storage/images/provider_product_rates/r2.jpg");
        reviews.Single(r => r!["user"] is null)!["images"]!.AsArray().Should().BeEmpty();
        products[1]!["product_details"]![0]!["features"]!.AsArray().Should().BeEmpty("decision 1: no features prints [] (Laravel 500)");

        var guest = (await OkAsync($"/api/client/providers/{s.User}?guest_token=g{s.N}"))["data"]!["products"]!.AsArray();
        guest[1]!["product_details"]![0]!["is_fav"]!.GetValue<bool>().Should().BeTrue();
        var buyer = (await OkAsync($"/api/client/providers/{client}"))["data"]!;
        (buyer["categories"]!.AsArray().Count, buyer["products"]!.AsArray().Count).Should().Be((0, 0), "any user, not only providers");
        (await api.SendAsync(HttpMethod.Get, "/api/client/providers/abc")).Status.Should().Be(HttpStatusCode.NotFound);
        await using (var db = api.CreateContext())
        {
            await db.Providers.Where(p => p.UserId == s.User).ExecuteUpdateAsync(x => x.SetProperty(p => p.ImageFile, (string?)null), Ct);
        }

        (await OkAsync("/api/client/providers"))["data"]!.AsArray().Single(p => p!["user_id"]!.GetValue<long>() == s.User)!["image"]!.GetValue<string>()
            .Should().Be("http://ewan.test/dashboardAssets/images/backgrounds/avatar.jpg");
    }

    [Fact]
    [Trait("Category", "Q06")]
    public async Task Categories_rate_titles_reject_reasons_and_the_filter()
    {
        var s = await ShopAsync();
        long second;
        await using (var db = api.CreateContext())
        {
            var hidden = NewCategory($"Hidden{s.N}", s.Root, true, false);
            hidden.IsActive = false;
            var sibling = NewCategory($"Sibling{s.N}", s.Root, true, false, -1);
            db.Categories.AddRange(hidden, sibling);
            db.ProviderCategories.Add(new ProviderCategory { ProviderUserId = s.User, CategoryId = s.SizeRoot });
            await db.SaveChangesAsync(Ct);
            second = sibling.Id;
        }

        Ids(await OkAsync($"/api/client/categories/{s.Root}")).Should().Equal(second, s.Leaf);
        Ids(await OkAsync("/api/client/categories/abc")).Should().BeEmpty();
        await using (var db = api.CreateContext())
        {
            var (mid, twin) = (NewCategory($"Mid{s.N}", s.Root, true, false), NewCategory($"Twin{s.N}", s.Root, true, false));
            db.Categories.AddRange(mid, twin);
            await db.SaveChangesAsync(Ct);
            db.Categories.AddRange(NewCategory($"Low{s.N}", mid.Id, true, false), NewCategory($"TwinLow{s.N}", twin.Id, true, false));
            await db.SaveChangesAsync(Ct);
            var listed = Ids(await OkAsync("/api/client/get_categories"));
            listed.Should().Contain([mid.Id, twin.Id]).And.NotContain([s.Root, s.Leaf]);
            listed.IndexOf(mid.Id).Should().BeLessThan(listed.IndexOf(twin.Id), "equal ordering falls back to the id");
        }

        // Q-06 (QC F128): a main category the store has no sub-category in (SizeRoot) is left out.
        var mine = (await OkAsync($"/api/client/get_categories?provider_id={s.User}"))["data"]!.AsArray();
        (mine.Count, mine[0]!["id"]!.GetValue<long>(), mine[0]!["sub_categories"]![0]!["id"]!.GetValue<long>())
            .Should().Be((1, s.Root, s.Leaf));
        Ids(await OkAsync("/api/client/get_categories?provider_id=999999")).Should().BeEmpty("decision 3: Laravel failed with a 500");
        await using (var db = api.CreateContext())
        {
            var sizeSub = NewCategory($"SizeSub{s.N}", s.SizeRoot, true, false);
            db.Categories.Add(sizeSub);
            await db.SaveChangesAsync(Ct);
            db.ProviderCategories.Add(new ProviderCategory { ProviderUserId = s.User, CategoryId = sizeSub.Id });
            await db.SaveChangesAsync(Ct);
        }

        Ids(await OkAsync($"/api/client/get_categories?provider_id={s.User}")).Should()
            .Equal(new[] { s.Root, s.SizeRoot }.Order(), "once the store has a sub-category under it the main shows, mains by id");

        (await OkAsync("/api/client/rate_titles"))["data"]!.AsArray().Should().NotBeEmpty();
        await using (var db = api.CreateContext())
        {
            db.RejectReasons.Add(new RejectReason { Type = $"t{s.N}", Translations = { new RejectReasonTranslation { Locale = "ar", Name = "x" } } });
            await db.SaveChangesAsync(Ct);
        }

        var reasons = (await OkAsync($"/api/client/reject_reasons?type=t{s.N}"))["data"]!.AsArray();
        (reasons.Count, reasons[0]!["name"]!.GetValue<string>(), reasons[0]!["desc"]).Should().Be((1, "", (JsonNode?)null));
        (await OkAsync("/api/client/reject_reasons"))["data"]!.AsArray().Count.Should().BeGreaterThan(1);

        var colour = (await OkAsync($"/api/client/category/{s.Root}/filter"))["data"]!;
        (colour["min_price"]!.GetValue<double>(), colour["max_price"]!.GetValue<double>(), colour["colors"]!.AsArray().Count > 0, colour["sizes"]!.AsArray().Count, colour["sort"]!.AsArray().Count)
            .Should().Be((40, 900, true, 0, 6));
        await using (var db = api.CreateContext())
        {
            var feature = await db.Features.OrderBy(f => f.Id).Select(f => f.Id).FirstAsync(Ct);
            var size = await db.Sizes.OrderBy(x => x.Id).Select(x => x.Id).FirstAsync(Ct);
            db.CategoryFeatures.Add(new CategoryFeature { CategoryId = s.SizeLeaf, FeatureId = feature });
            db.CategorySizes.Add(new CategorySize { CategoryId = s.SizeRoot, SizeId = size });
            var empty = NewCategory($"Empty{s.N}", null, false, false);
            db.Categories.Add(empty);
            await db.SaveChangesAsync(Ct);
            var bare = (await OkAsync($"/api/client/category/{empty.Id}/filter"))["data"]!;
            (bare["min_price"]!.GetValue<double>(), bare["colors"]!.AsArray().Count).Should().Be((0, 0));
        }

        var sized = (await OkAsync($"/api/client/category/{s.SizeLeaf}/filter", locale: "ar"))["data"]!;
        (sized["sizes"]!.AsArray().Count, sized["features"]![0]!["feature"]!["id"], sized["features"]![0]!["value"], sized["colors"]!.AsArray().Count)
            .Should().Match<(int, JsonNode?, JsonNode?, int)>(x => x.Item1 == 1 && x.Item2 != null && x.Item3 == null && x.Item4 == 0, "decision 2");
        (await api.SendAsync(HttpMethod.Get, "/api/client/category/abc/filter")).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Category_products_filter_and_sort()
    {
        var s = await ShopAsync();
        var path = $"/api/client/category/{s.Root}/products";
        Ids(await OkAsync(path)).Should().Equal(s.PlainListing, s.Listing);
        Ids(await OkAsync($"/api/client/category/{s.Leaf}/products?sorted=price_low_to_high")).Should().Equal(s.PlainListing, s.Listing);
        Ids(await OkAsync(path + "?sorted=price_high_to_low")).Should().Equal(s.Listing, s.PlainListing);
        Ids(await OkAsync(path + "?sorted=top_rate")).Should().Equal(s.Listing, s.PlainListing);
        Ids(await OkAsync(path + "?sorted=new_arrival")).Should().HaveCount(2);
        Ids(await OkAsync(path + "?sorted=recommended")).Should().BeEquivalentTo([s.Listing, s.PlainListing]);
        Ids(await OkAsync(path + "?from_price=100&to_price=1000")).Should().Equal(s.PlainListing);
        Ids(await OkAsync(path + "?from_price=abc&to_price=50.5")).Should().Equal(s.Listing);
        Ids(await OkAsync(path + $"?provider_id={s.User}")).Should().HaveCount(2);
        Ids(await OkAsync(path + "?provider_id=999999")).Should().BeEmpty();

        await using var db = api.CreateContext();
        var variant = await db.ProductVariants.SingleAsync(v => v.Id == s.Variant, Ct);
        var value = await db.FeatureValues.OrderBy(v => v.Id).FirstAsync(Ct);
        Ids(await OkAsync(path + $"?color_ids=[{variant.ColorId}]&size_ids=[{variant.SizeId}]")).Should().Equal(s.Listing);
        Ids(await OkAsync(path + $"?features=[{{\"feature_id\":{value.FeatureId},\"value_id\":\"{value.Id}\"}}]")).Should().ContainSingle().Which.Should().Be(s.Listing, "decision 4: loose ids match");
        Ids(await OkAsync(path + "?features=[{\"feature_id\":1,\"value_id\":999999},5]")).Should().BeEmpty();
        Ids(await OkAsync(path + "?features=[]")).Should().HaveCount(2);
        Ids(await OkAsync(path + "?features=[{\"value_id\":null}]")).Should().BeEmpty();
        Ids(await OkAsync(path + "?features=oops")).Should().HaveCount(2, "unreadable features filter nothing out but need a live variant");

        Ids(await OkAsync(path + "?sorted=most_popular")).Should().BeEmpty("only listings with order lines (Laravel's inner join)");
        var order = await db.Orders.OrderBy(o => o.Id).FirstAsync(Ct);
        db.OrderItems.AddRange(
            new OrderItem { OrderId = order.Id, ProviderListingVariantId = s.PlainListingVariant, Quantity = 1, Price = 1, MainPrice = 1, TotalPrice = 1 },
            new OrderItem { OrderId = order.Id, ProviderListingVariantId = s.PlainListingVariant, Quantity = 1, Price = 1, MainPrice = 1, TotalPrice = 1 },
            new OrderItem { OrderId = order.Id, ProviderListingVariantId = s.ListingVariant, Quantity = 1, Price = 1, MainPrice = 1, TotalPrice = 1 });
        await db.SaveChangesAsync(Ct);
        Ids(await OkAsync(path + "?sorted=most_popular")).Should().Equal(s.PlainListing, s.Listing);
        (await api.SendAsync(HttpMethod.Get, "/api/client/category/999999/products")).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    [Trait("Category", "Q06")]
    public async Task Product_page_prints_the_listing_and_related_listings()
    {
        var s = await ShopAsync();
        var goneUser = await GoneUserAsync();
        var body = await OkAsync($"/api/client/products/{s.Listing}");
        var data = body["data"]!;
        (data["code"], data["color"]!.AsArray().Count, data["return_policy"]!.ToJsonString(), data["media"]!.AsArray().Count, data["product_details"]![0]!["media"]!.AsArray().Count)
            .Should().Be(((JsonNode?)null, 1, "false", 2, 1));
        Ids(new JsonObject { ["data"] = body["products"]!.DeepClone() }).Should().Contain([s.Listing, s.PlainListing]);

        await using (var db = api.CreateContext())
        {
            var lonely = NewProduct($"Lonely{s.N}", "x", s.User);
            db.Products.Add(lonely);
            await db.SaveChangesAsync(Ct);
            lonely.Variants.Add(new ProductVariant { Quantity = 1, Price = 1, Features = "{\"x\":1}", CreatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync(Ct);
            var listing = new ProviderListing { ProviderUserId = s.User, ProductId = lonely.Id, Variants = { new ProviderListingVariant { ProductVariantId = lonely.Variants[0].Id, Quantity = 1, Price = 1 } } };
            var goneListing = new ProviderListing { ProviderUserId = goneUser, ProductId = lonely.Id, Variants = { new ProviderListingVariant { ProductVariantId = lonely.Variants[0].Id, Quantity = 1, Price = 1 } } };
            db.ProviderListings.AddRange(listing, goneListing);
            await db.SaveChangesAsync(Ct);
            var page = await OkAsync($"/api/client/products/{listing.Id}");
            (page["products"]!.AsArray().Count, page["data"]!["product_details"]![0]!["size"]).Should()
                .Be((0, (JsonNode?)null), "no category: no related listings (Laravel 500)");
            page["data"]!["product_details"]![0]!["features"]!.AsArray().Should().BeEmpty();

            // Q-06 (Q02-N2): a deleted store's listing is no longer on sale (Laravel showed it without a store).
            (await api.SendAsync(HttpMethod.Get, $"/api/client/products/{goneListing.Id}")).Status.Should().Be(HttpStatusCode.NotFound);
            db.ProductCategories.Add(new ProductCategory { ProductId = lonely.Id, CategoryId = s.Leaf });
            await db.SaveChangesAsync(Ct);
            Ids(await OkAsync($"/api/client/category/{s.Leaf}/products")).Should().Contain(listing.Id).And.NotContain(goneListing.Id);
            lonely.DeletedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(Ct);
            var gone = (await OkAsync($"/api/client/products/{listing.Id}"))["data"]!;
            (gone["name"], gone["media"]!.AsArray().Count).Should().Be(((JsonNode?)null, 0));
            var simple = await OkAsync($"/api/client/category/{s.Leaf}/products?sorted=top_rate");
            simple["data"]!.AsArray().Should().NotContain(p => p!["id"]!.GetValue<long>() == listing.Id);
        }

        (await api.SendAsync(HttpMethod.Get, "/api/client/products/999999")).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Search_remembers_guest_searches_and_hides_unverified_products()
    {
        var s = await ShopAsync();
        await using (var db = api.CreateContext())
        {
            var hidden = NewProduct($"Hidden{s.N}", $"glossy{s.N}", s.User, "pending");
            db.Products.Add(hidden);
            await db.SaveChangesAsync(Ct);
            db.ProviderListings.Add(new ProviderListing { ProviderUserId = s.User, ProductId = hidden.Id });
            db.Searches.Add(new Search { UserId = s.User, Name = $"provider only {s.N}" });
            await db.SaveChangesAsync(Ct);
        }

        var token = $"gs{s.N}";
        Ids(await OkAsync($"/api/client/products/search?type=product&name=glossy{s.N}&guest_token={token}")).Should().ContainSingle().Which.Should().Be(s.Listing, "decision 6");
        Ids(await OkAsync($"/api/client/products/search?type=product&name=glossy{s.N}&guest_token={token}")).Should().HaveCount(1);
        Ids(await OkAsync($"/api/client/products/search?type=product&name=Pl&guest_token={token}", s.Token)).Should().Contain(s.PlainListing);
        var stores = await OkAsync($"/api/client/products/search?type=provider&name=Shop&guest_token={token}", s.Token);
        stores["data"]!.AsArray().Should().Contain(p => p!["user_id"]!.GetValue<long>() == s.User);
        stores["data"]![0]!["categories"]!.AsArray().Should().NotBeEmpty();
        (await OkAsync("/api/client/products/search?type=provider"))["data"]!.AsArray().Should().NotBeEmpty();

        using (var client = api.Factory.CreateClient())
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/client/products/search?type=other");
            request.Headers.Host = "ewan.test";
            using var response = await client.SendAsync(request, Ct);
            (response.StatusCode, await response.Content.ReadAsStringAsync(Ct)).Should().Be((HttpStatusCode.OK, ""), "decision 8");
        }

        var history = await OkAsync($"/api/client/get_search_history?guest_token={token}");
        var mine = history["data"]!.AsArray();
        (mine.Count, mine[0]!["name"]!.GetValue<string>(), history["popular"]!.AsArray().Count > 0).Should().Be((2, $"glossy{s.N}", true));
        (await OkAsync("/api/client/get_search_history"))["data"]!.AsArray().Should().BeEmpty("decision 7");
        await OkAsync("/api/client/clear_search_history");
        await OkAsync($"/api/client/clear_search_history?guest_token={token}&search_id={mine[0]!["id"]}");
        Ids(await OkAsync($"/api/client/get_search_history?guest_token={token}")).Should().HaveCount(1);
        await OkAsync($"/api/client/clear_search_history?guest_token={token}");
        Ids(await OkAsync($"/api/client/get_search_history?guest_token={token}")).Should().BeEmpty();
    }

    [Fact]
    public async Task Provider_category_products_list_the_users_own_products()
    {
        var s = await ShopAsync();
        Ids(await OkAsync($"/api/client/provider/{s.User}/category/{s.Leaf}/products")).Should().Equal(s.Plain, s.Product);
        (await api.SendAsync(HttpMethod.Get, $"/api/client/provider/999999/category/{s.Leaf}/products")).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendAsync(HttpMethod.Get, $"/api/client/provider/{s.User}/category/999999/products")).Status.Should().Be(HttpStatusCode.NotFound);
    }
}
