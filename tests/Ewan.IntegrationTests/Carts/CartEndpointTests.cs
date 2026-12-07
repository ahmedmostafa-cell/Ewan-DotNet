using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Ewan.Application.Identity;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Auth;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Carts;

/// <summary>S-041: the client cart of the token user, else the guest token — lines, pricing, reorder.</summary>
[Trait("Category", "S041")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class CartEndpointTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string Password = "Secret12!";
    private const string K = "/api/client/carts";
    private static readonly string[] CouponKeys = ["V", "P", "Q", "N", "F", "X", "B", "S"];
    private static int _sequence = 400;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A: offer 8 (price 10), stock 5, colour and size · B: price 20, stock 3 · C: a storeless seller's · G: a gone product's.</summary>
    private sealed record Setup(int N, long Buyer, string Token, long A, long B, long C, long G, long Home, long Office, long Seller);

    private async Task<(long Id, string Token)> AccountAsync(string phone, bool login, decimal? lat = null, decimal? lng = null)
    {
        await using var db = api.CreateContext();
        var saudi = await db.Countries.FirstAsync(c => c.PhoneCode == "966", Ct);
        var user = new User
        {
            AccountType = AccountTypes.Provider,
            FullName = "Cart " + phone,
            Email = "ct" + phone + "@ewan.test",
            PhoneCode = "966",
            Phone = phone,
            Password = LaravelPasswordHasher.Hash(Password),
            IsActive = true,
            PhoneVerifiedAt = DateTime.UtcNow,
            CountryId = saudi.Id,
            Provider = login ? new Provider { StoreName = "Cart " + phone, PhoneCode = "966", Phone = phone, RegisterCompleteStep = 2, Lat = lat, Lng = lng } : null,
        };
        db.Users.Add(user);
        await db.SaveChangesAsync(Ct);
        if (!login)
        {
            return (user.Id, "");
        }

        var (_, body) = await api.PostAsync("/api/provider/login", new JsonObject
        {
            ["phone"] = phone,
            ["password"] = Password,
            ["country_id"] = 1,
            ["device_token"] = "ct-" + phone,
            ["type"] = "android",
        });
        return (user.Id, (body["data"]?["token"] ?? body["token"])!.GetValue<string>());
    }

    private async Task<Setup> SetupAsync()
    {
        var n = Interlocked.Increment(ref _sequence);
        string Phone(int k) => "517" + (n * 10 + k).ToString("D6", CultureInfo.InvariantCulture);
        var (seller, _) = await AccountAsync(Phone(1), true, 24.7m, 46.6m);
        var (storeless, _) = await AccountAsync(Phone(2), false);
        var (buyer, token) = await AccountAsync(Phone(3), true);
        await using var db = api.CreateContext();
        var color = await db.Colors.OrderBy(c => c.Id).Select(c => c.Id).FirstAsync(Ct);
        var size = await db.Sizes.OrderBy(s => s.Id).Select(s => s.Id).FirstAsync(Ct);
        Product Make(string name, bool coloured)
        {
            var product = new Product { Code = "C" + n + name, VerificationStatus = "verified", CreatedAt = DateTime.UtcNow };
            product.Translations.Add(new ProductTranslation { Locale = "en", Name = "Cart " + name, Slug = "cart-" + name + n });
            product.Variants.Add(new ProductVariant { ColorId = coloured ? color : null, SizeId = coloured ? size : null, Quantity = 9, Price = 10, CreatedAt = DateTime.UtcNow });
            return product;
        }

        var (pa, pb, pc, pg) = (Make("a", true), Make("b", false), Make("c", false), Make("g", false));
        db.Products.AddRange(pa, pb, pc, pg);
        await db.SaveChangesAsync(Ct);
        ProviderListingVariant List(long owner, Product p, int stock, decimal price, decimal? offer)
        {
            var listing = new ProviderListing
            {
                ProviderUserId = owner,
                ProductId = p.Id,
                Variants = { new ProviderListingVariant { ProductVariantId = p.Variants[0].Id, Quantity = stock, Price = price, PriceAfter = offer, IsOffer = offer is not null, Percentage = offer is null ? null : 20 } },
            };
            db.ProviderListings.Add(listing);
            return listing.Variants[0];
        }

        var (a, b, c, g) = (List(seller, pa, 5, 10, 8), List(seller, pb, 3, 20, null), List(storeless, pc, 5, 30, null), List(seller, pg, 5, 4, null));
        var saudi = await db.Countries.FirstAsync(x => x.PhoneCode == "966", Ct);
        var shipping = new City { CountryId = saudi.Id, IsShipping = true, ShippingPrice = 7 };
        var free = new City { CountryId = saudi.Id, IsShipping = false, ShippingPrice = 9 };
        db.Cities.AddRange(shipping, free);
        await db.SaveChangesAsync(Ct);
        Address Place(bool isDefault, decimal lat, decimal lng, long? city) => new()
        {
            UserId = buyer,
            IsDefault = isDefault,
            Lat = lat,
            Lng = lng,
            CityId = city,
            FullName = "Buyer",
            Name = "Place",
            PhoneCode = "966",
            Phone = Phone(3),
        };
        var (home, office) = (Place(true, 24.8m, 46.7m, shipping.Id), Place(false, 24.7m, 46.6m, free.Id));
        db.Addresses.AddRange(home, office);
        await db.SaveChangesAsync(Ct);
        return new Setup(n, buyer, token, a.Id, b.Id, c.Id, g.Id, home.Id, office.Id, seller);
    }

    private static JsonObject Line(long variant, object quantity, string? guest = null)
    {
        var json = new JsonObject { ["provider_product_detail_id"] = variant, ["quantity"] = JsonValue.Create(quantity) };
        if (guest is not null)
        {
            json["guest_token"] = guest;
        }

        return json;
    }

    private async Task<JsonNode> OkAsync(HttpMethod method, string path, JsonNode? json = null, string? token = null)
    {
        var (status, body) = await api.SendAsync(method, path, json, token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        return body;
    }

    private async Task<HttpStatusCode> StatusAsync(HttpMethod method, string path, JsonNode? json = null, string? token = null) =>
        (await api.SendAsync(method, path, json, token)).Status;

    private static double Num(JsonNode body, string key) => body[key]!.GetValue<double>();

    private static List<long> Lines(JsonNode body) => [.. body["data"]!["items"]!.AsArray().Select(i => i!["id"]!.GetValue<long>())];

    /// <summary>Runs <paramref name="body"/> with the given settings (null removes the row), then restores them.</summary>
    private async Task WithSettingsAsync(Dictionary<string, string?> values, Func<Task> body)
    {
        List<Setting> saved;
        await using (var db = api.CreateContext())
        {
            saved = await db.Settings.AsNoTracking().Where(s => values.Keys.Contains(s.Key)).ToListAsync(Ct);
            db.Settings.RemoveRange(await db.Settings.Where(s => values.Keys.Contains(s.Key)).ToListAsync(Ct));
            db.Settings.AddRange(values.Where(v => v.Value is not null).Select(v => new Setting { Key = v.Key, Value = v.Value }));
            await db.SaveChangesAsync(Ct);
        }

        try
        {
            await body();
        }
        finally
        {
            await using var db = api.CreateContext();
            db.Settings.RemoveRange(await db.Settings.Where(s => values.Keys.Contains(s.Key)).ToListAsync(Ct));
            db.Settings.AddRange(saved.Select(s => new Setting { Key = s.Key, Value = s.Value, Type = s.Type }));
            await db.SaveChangesAsync(Ct);
        }
    }

    [Fact]
    public async Task Guests_fill_change_and_empty_their_own_cart()
    {
        var s = await SetupAsync();
        var guest = $"cg{s.N}";
        var empty = await OkAsync(HttpMethod.Get, K + "?guest_token=" + guest);
        (empty["data"], empty["message"]!.GetValue<string>(), Num(empty, "count_of_cart")).Should().Be(((JsonNode?)null, "cart is empty", 0d), "decision 1: Laravel answered 500");

        (await StatusAsync(HttpMethod.Post, K, new JsonObject())).Should().Be(HttpStatusCode.UnprocessableEntity);
        (await StatusAsync(HttpMethod.Post, K, Line(s.A, 1))).Should().Be(HttpStatusCode.UnprocessableEntity, "a guest needs a token");
        (await StatusAsync(HttpMethod.Post, K, new JsonObject { ["provider_product_detail_id"] = new JsonArray(s.A), ["quantity"] = 1, ["guest_token"] = new JsonArray("x") }))
            .Should().Be(HttpStatusCode.UnprocessableEntity);
        (await StatusAsync(HttpMethod.Post, K, Line(s.A, "abc", guest))).Should().Be(HttpStatusCode.UnprocessableEntity, "decision 5: validation answers");
        (await StatusAsync(HttpMethod.Post, K, Line(s.A, true, guest))).Should().Be(HttpStatusCode.UnprocessableEntity);
        (await StatusAsync(HttpMethod.Post, K, Line(s.A, 6, guest))).Should().Be(HttpStatusCode.UnprocessableEntity, "stock 5");

        var first = await OkAsync(HttpMethod.Post, K, Line(s.A, 2, guest));
        var line = Lines(first).Single();
        (await StatusAsync(HttpMethod.Post, K, Line(s.A, 4, guest))).Should().Be(HttpStatusCode.UnprocessableEntity, "2 in the cart + 4 > 5");
        (await StatusAsync(HttpMethod.Post, K, new JsonObject { ["provider_product_detail_id"] = s.A, ["guest_token"] = guest })).Should().Be(HttpStatusCode.UnprocessableEntity, "quantity required");
        var two = await OkAsync(HttpMethod.Post, K, Line(s.A, 1.5, guest));
        (two["data"]!["items"]![0]!["quantity"]!.GetValue<double>(), Num(two, "total_product")).Should().Be((4d, 32d), "1.5 is stored rounded, 4 × offer 8");
        var detail = two["data"]!["items"]![0]!["product_detail"]!;
        (detail["color"]!["id"] is not null, detail["size"]!["id"] is not null, detail["price_after"]!.GetValue<double>(), two["data"]!["store"]!["store_name"]!.GetValue<string>())
            .Should().Be((true, true, 8d, $"Cart 517{s.N * 10 + 1:D6}"));
        var full = await OkAsync(HttpMethod.Post, K, Line(s.B, 1, guest));
        (Lines(full).Count, Num(full, "total_product"), Num(full, "count_of_cart")).Should().Be((2, 52d, 5d));

        var other = $"ch{s.N}";
        var theirs = Lines(await OkAsync(HttpMethod.Post, K, Line(s.B, 1, other))).Single();
        (await StatusAsync(HttpMethod.Delete, $"{K}/{theirs}?guest_token={guest}")).Should().Be(HttpStatusCode.NotFound, "decision 2: not the guest's line");

        var counted = await OkAsync(HttpMethod.Put, K + "/update_count", new JsonObject { ["cart_product_id"] = line, ["count"] = 1, ["guest_token"] = guest });
        Num(counted, "count_of_cart").Should().Be(2);
        (await StatusAsync(HttpMethod.Put, K + "/update_count", new JsonObject { ["cart_product_id"] = line, ["count"] = 9, ["guest_token"] = guest })).Should().Be(HttpStatusCode.UnprocessableEntity);
        (await StatusAsync(HttpMethod.Put, K + "/update_count", new JsonObject { ["cart_product_id"] = line, ["guest_token"] = guest })).Should().Be(HttpStatusCode.UnprocessableEntity);
        (await StatusAsync(HttpMethod.Put, K + "/update_count", new JsonObject { ["cart_product_id"] = theirs, ["count"] = 1, ["guest_token"] = guest })).Should().Be(HttpStatusCode.NotFound);

        var one = await OkAsync(HttpMethod.Delete, $"{K}/{line}?guest_token={guest}");
        (Lines(one).Count, one["message"]!.GetValue<string>()).Should().Be((1, "deleted successfully"));
        var none = await OkAsync(HttpMethod.Delete, $"{K}/{Lines(one).Single()}?guest_token={guest}");
        (none["data"], none["message"]!.GetValue<string>()).Should().Be(((JsonNode?)null, "cart is empty"), "the last line takes the cart");
        (await OkAsync(HttpMethod.Delete, K + "?guest_token=" + other))["data"].Should().BeNull();
        (await OkAsync(HttpMethod.Delete, K + "?guest_token=" + other))["data"].Should().BeNull("nothing left to delete");

        await using (var db = api.CreateContext())
        {
            db.Carts.Add(new Cart { GuestToken = "bare" + s.N });
            await db.SaveChangesAsync(Ct);
        }

        (await OkAsync(HttpMethod.Get, K + "?guest_token=bare" + s.N))["data"].Should().BeNull();
        await using (var db = api.CreateContext())
        {
            (await db.Carts.AnyAsync(c => c.GuestToken == "bare" + s.N, Ct)).Should().BeFalse("a cart without lines is dropped");
        }
    }

    [Fact]
    public async Task Users_cart_is_priced_by_address_coupon_and_settings()
    {
        var s = await SetupAsync();
        var t = s.Token;
        await OkAsync(HttpMethod.Post, K, Line(s.A, 2, "ignored"), t);
        var priced = await OkAsync(HttpMethod.Post, K, Line(s.B, 1), t);
        Num(priced, "total_product").Should().Be(36, "2 × 8 + 20");
        var aLine = Lines(priced)[0];
        Num(await OkAsync(HttpMethod.Put, K + "/update_count", new JsonObject { ["cart_product_id"] = aLine, ["count"] = 2 }, t), "count_of_cart").Should().Be(3);
        await using (var db = api.CreateContext())
        {
            (await db.Carts.Where(c => c.UserId == s.Buyer).Select(c => c.GuestToken).SingleAsync(Ct)).Should().BeNull("a user's cart ignores guest_token");
        }

        var codes = CouponKeys.ToDictionary(c => c, c => c + "cp" + s.N);
        await using (var db = api.CreateContext())
        {
            db.Coupons.AddRange(
                new Coupon { Code = codes["V"], DiscountType = "value", DiscountAmount = 5 },
                new Coupon { Code = codes["P"], DiscountType = "percentage", DiscountAmount = 50, MaxDiscount = 10 },
                new Coupon { Code = codes["Q"], DiscountType = "percentage", DiscountAmount = 10, MaxDiscount = 100 },
                new Coupon { Code = codes["N"], DiscountType = "percentage", DiscountAmount = 10, ApplyCouponOn = "products" },
                new Coupon { Code = codes["F"], DiscountType = "fixed", DiscountAmount = 50, MaxDiscount = 1 },
                new Coupon { Code = codes["X"], DiscountType = "value", DiscountAmount = 100 },
                new Coupon { Code = codes["B"], DiscountType = "percentage", DiscountAmount = 10 },
                new Coupon { Code = codes["S"], DiscountType = "value", DiscountAmount = 1, AdditionOptions = "free_shipping" });
            await db.SaveChangesAsync(Ct);
        }

        await WithSettingsAsync(new() { ["vat_percentage"] = "10", ["shipping_on"] = "distance", ["shipping_price"] = "2", ["total_product_for_discount_shipping"] = null }, async () =>
        {
            var home = await OkAsync(HttpMethod.Get, K, token: t);
            var shipping = Num(home, "shipping_price");
            (shipping > 0, Num(home, "vat_price"), Num(home, "vat_percentage")).Should().Be((true, 3.6, 10d));
            Num(home, "total_price").Should().BeApproximately(39.6 + (shipping / 0.75), 0.02, "the total adds the raw shipping; the figure shows 75%");
            var office = await OkAsync(HttpMethod.Get, K + "?address_id=" + s.Office, token: t);
            (Num(office, "shipping_price"), Num(office, "total_price")).Should().Be((0d, 39.6), "the office is at the store");
            Num(await OkAsync(HttpMethod.Get, K + "?address_id=999999", token: t), "shipping_price").Should().Be(0, "an unknown address ships nothing");

            async Task<(double Coupon, double Total)> Coupon(string code)
            {
                var body = await OkAsync(HttpMethod.Get, K + "?address_id=" + s.Office + "&code=" + code, token: t);
                return (Num(body, "coupon_price"), Num(body, "total_price"));
            }

            (await Coupon(codes["V"])).Should().Be((5d, 34.6));
            (await Coupon(codes["P"])).Should().Be((10d, 29.6), "50% capped at 10");
            (await Coupon(codes["Q"])).Should().Be((3.6, 36d));
            (await Coupon(codes["B"])).Should().Be((3.6, 36d));
            (await Coupon(codes["N"])).Should().Be((0d, 39.6), "not on all products: no base");
            (await Coupon(codes["F"])).Should().Be((18d, 21.6), "a non-percentage type is never capped");
            (await Coupon(codes["X"])).Should().Be((100d, 3.6), "more than the lines: shipping and VAT only");
            (await Coupon("nope" + s.N)).Should().Be((0d, 39.6));
            Num(await OkAsync(HttpMethod.Get, K + "?code=" + codes["S"], token: t), "shipping_price").Should().Be(0, "free shipping");
        });

        await WithSettingsAsync(new() { ["vat_percentage"] = null, ["shipping_on"] = null, ["shipping_price"] = null, ["total_product_for_discount_shipping"] = "30" }, async () =>
        {
            var body = await OkAsync(HttpMethod.Get, K, token: t);
            (Num(body, "vat_percentage"), Num(body, "shipping_price")).Should().Be((1d, 0d), "VAT defaults to 1%; 36 ≥ 30 ships free");
        });

        await WithSettingsAsync(new() { ["vat_percentage"] = "abc", ["shipping_on"] = null, ["shipping_price"] = null, ["total_product_for_discount_shipping"] = "0.0" }, async () =>
        {
            var body = await OkAsync(HttpMethod.Get, K, token: t);
            (Num(body, "vat_price"), Num(body, "shipping_price") > 0).Should().Be((0d, true), "distance by default at 1 per km");
        });

        await WithSettingsAsync(new() { ["shipping_on"] = "city", ["total_product_for_discount_shipping"] = "100" }, async () =>
        {
            Num(await OkAsync(HttpMethod.Get, K, token: t), "shipping_price").Should().Be(5.25, "the home city ships at 7 (× 75%)");
            Num(await OkAsync(HttpMethod.Get, K + "?address_id=" + s.Office, token: t), "shipping_price").Should().Be(0, "the office city does not ship");
            await using (var db = api.CreateContext())
            {
                await db.Addresses.Where(a => a.Id == s.Office).ExecuteUpdateAsync(u => u.SetProperty(a => a.CityId, (long?)null), Ct);
            }

            Num(await OkAsync(HttpMethod.Get, K + "?address_id=" + s.Office, token: t), "shipping_price").Should().Be(0, "no city");
        });

        await WithSettingsAsync(new() { ["shipping_on"] = "zone" }, async () =>
            Num(await OkAsync(HttpMethod.Get, K, token: t), "shipping_price").Should().Be(0, "an unknown mode ships nothing"));

        // A storeless seller's line and a gone product: shipping per provider, store from the first line.
        await OkAsync(HttpMethod.Delete, K, token: t);
        await OkAsync(HttpMethod.Post, K, Line(s.C, 1), t);
        await OkAsync(HttpMethod.Post, K, Line(s.G, 1), t);
        await using (var db = api.CreateContext())
        {
            var gone = await db.ProviderListingVariants.Where(v => v.Id == s.G).Select(v => v.ProviderListingId).SingleAsync(Ct);
            var product = await db.ProviderListings.Where(l => l.Id == gone).Select(l => l.ProductId).SingleAsync(Ct);
            await db.Products.Where(p => p.Id == product).ExecuteUpdateAsync(u => u.SetProperty(p => p.DeletedAt, DateTime.UtcNow), Ct);
        }

        await WithSettingsAsync(new() { ["shipping_on"] = "city", ["total_product_for_discount_shipping"] = null }, async () =>
        {
            var mixed = await OkAsync(HttpMethod.Get, K, token: t);
            (mixed["data"]!["store"], mixed["data"]!["items"]![1]!["product_detail"]!["name"], Num(mixed, "shipping_price"))
                .Should().Be(((JsonNode?)null, (JsonNode?)null, 10.5), "two providers: 7 × 2 × 75%");
        });

        await WithSettingsAsync(new() { ["shipping_on"] = "distance", ["shipping_price"] = "1", ["total_product_for_discount_shipping"] = null }, async () =>
            Num(await OkAsync(HttpMethod.Get, K, token: t), "shipping_price").Should().BeGreaterThan(1000, "a storeless cart measures from 0,0"));
    }

    [Fact]
    public async Task Reorder_replaces_the_users_cart_with_the_orders_lines()
    {
        var s = await SetupAsync();
        long order, shortOrder;
        await using (var db = api.CreateContext())
        {
            Order Make(int quantity) => new()
            {
                UserId = s.Buyer,
                ProviderUserId = s.Seller,
                AddressId = s.Office,
                ReceiptCode = "R" + s.N + quantity,
                Items = { new OrderItem { ProviderListingVariantId = s.A, Quantity = quantity }, new OrderItem { ProviderListingVariantId = s.A, Quantity = 1 }, new OrderItem { ProviderListingVariantId = s.B, Quantity = 1 } },
            };
            var checkout = new Checkout { UserId = s.Buyer, Code = "K" + s.N };
            var (ok, tooMany) = (Make(2), Make(9));
            checkout.Orders.Add(ok);
            checkout.Orders.Add(tooMany);
            db.Checkouts.Add(checkout);
            await db.SaveChangesAsync(Ct);
            (order, shortOrder) = (ok.Id, tooMany.Id);
        }

        var (failed, body) = await api.PostAsync($"{K}/reorder/{order}");
        (failed, body["message"]!.GetValue<string>()).Should().Be((HttpStatusCode.InternalServerError, "The data was not saved, please try again"), "no user: Laravel's caught 500");
        (await StatusAsync(HttpMethod.Post, $"{K}/reorder/999999", token: s.Token)).Should().Be(HttpStatusCode.InternalServerError);

        await OkAsync(HttpMethod.Post, K, Line(s.C, 1), s.Token);
        (await StatusAsync(HttpMethod.Post, $"{K}/reorder/{shortOrder}", token: s.Token)).Should().Be(HttpStatusCode.UnprocessableEntity);
        Lines(await OkAsync(HttpMethod.Get, K, token: s.Token)).Should().ContainSingle("a refused reorder leaves the cart");

        var re = await OkAsync(HttpMethod.Post, $"{K}/reorder/{order}", token: s.Token);
        (Lines(re).Count, Num(re, "count_of_cart"), Num(re, "total_product")).Should().Be((2, 4d, 44d), "the C line is gone; A's two lines merge (3 × 8) + 20");
    }
}
