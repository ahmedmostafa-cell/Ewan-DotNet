using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Ewan.Application.Identity;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Auth;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Orders;

/// <summary>S-043: checkout (one order per store, one projection, one payment) and the card confirmation.</summary>
[Trait("Category", "S043")]
[Collection(SeededDatabaseGroup.Name)]
public sealed partial class CheckoutEndpointTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string Password = "Secret12!";
    private const string O = "/api/client/orders";
    private static readonly string[] ErrorKeys = ["address_id", "pay_type", "code", "note"];
    private static readonly string[] MessageFirst = ["status", "message", "data"];
    private static readonly string[] DataFirst = ["status", "data", "message"];
    private static readonly decimal[] Allocated = [36.75m, 43.05m];
    private static int _sequence = 700;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// S1 (a store at 24.7,46.6) sells V1 (offer 8 of 10, stock 5, product variant PV1 stock 9) and V2 (20, stock 3); S2 (no
    /// store row) sells V3 (30, stock 5); both keep 100 in their wallets. Home ships (city price 7), NoShip's city does not,
    /// NoCity has no city; Other is another user's address.
    /// </summary>
    private sealed record Shop(int N, long Buyer, string Token, long S1, long S2, long V1, long V2, long V3, long PV1, long Home, long NoShip, long NoCity, long Other);

    private async Task<(long Id, string Token)> AccountAsync(string phone, bool store, bool login, decimal? wallet, decimal? lat = null, decimal? lng = null)
    {
        await using var db = api.CreateContext();
        var saudi = await db.Countries.FirstAsync(c => c.PhoneCode == "966", Ct);
        var user = new User
        {
            AccountType = AccountTypes.Provider,
            FullName = "Checkout " + phone,
            Email = "co" + phone + "@ewan.test",
            PhoneCode = "966",
            Phone = phone,
            Password = LaravelPasswordHasher.Hash(Password),
            IsActive = true,
            PhoneVerifiedAt = DateTime.UtcNow,
            CountryId = saudi.Id,
            Provider = store ? new Provider { StoreName = "Checkout " + phone, PhoneCode = "966", Phone = phone, RegisterCompleteStep = 2, Lat = lat, Lng = lng } : null,
        };
        db.Users.Add(user);
        await db.SaveChangesAsync(Ct);
        if (wallet is { } balance)
        {
            db.Wallets.Add(new Wallet { UserId = user.Id, Balance = balance });
            await db.SaveChangesAsync(Ct);
        }

        if (!login)
        {
            return (user.Id, "");
        }

        var (_, body) = await api.PostAsync("/api/provider/login", new JsonObject
        {
            ["phone"] = phone,
            ["password"] = Password,
            ["country_id"] = 1,
            ["device_token"] = "co-" + phone,
            ["type"] = "android",
        });
        return (user.Id, (body["data"]?["token"] ?? body["token"])!.GetValue<string>());
    }

    private async Task<Shop> ShopAsync()
    {
        var n = Interlocked.Increment(ref _sequence);
        string Phone(int k) => "519" + (n * 10 + k).ToString("D6", CultureInfo.InvariantCulture);
        var (s1, _) = await AccountAsync(Phone(1), true, false, 100, 24.7m, 46.6m);
        var (s2, _) = await AccountAsync(Phone(2), false, false, 100);
        var (other, _) = await AccountAsync(Phone(4), false, false, null);
        var (buyer, token) = await AccountAsync(Phone(3), true, true, null);
        await using var db = api.CreateContext();
        Product Make(string name)
        {
            var product = new Product { Code = "O" + n + name, VerificationStatus = "verified", CreatedAt = DateTime.UtcNow };
            product.Translations.Add(new ProductTranslation { Locale = "en", Name = "Order " + name, Slug = "order-" + name + n });
            product.Variants.Add(new ProductVariant { Quantity = 9, Price = 10, CreatedAt = DateTime.UtcNow });
            return product;
        }

        var (pa, pb, pc) = (Make("a"), Make("b"), Make("c"));
        db.Products.AddRange(pa, pb, pc);
        await db.SaveChangesAsync(Ct);
        ProviderListingVariant List(long owner, Product p, int stock, decimal price, decimal? offer)
        {
            var listing = new ProviderListing
            {
                ProviderUserId = owner,
                ProductId = p.Id,
                Variants = { new ProviderListingVariant { ProductVariantId = p.Variants[0].Id, Quantity = stock, Price = price, PriceAfter = offer, IsOffer = offer is not null } },
            };
            db.ProviderListings.Add(listing);
            return listing.Variants[0];
        }

        var (v1, v2, v3) = (List(s1, pa, 5, 10, 8), List(s1, pb, 3, 20, null), List(s2, pc, 5, 30, null));
        var saudi = await db.Countries.FirstAsync(x => x.PhoneCode == "966", Ct);
        var (ships, none) = (new City { CountryId = saudi.Id, IsShipping = true, ShippingPrice = 7 }, new City { CountryId = saudi.Id, IsShipping = false, ShippingPrice = 9 });
        db.Cities.AddRange(ships, none);
        await db.SaveChangesAsync(Ct);
        Address Place(long user, long? city) => new()
        {
            UserId = user,
            IsDefault = true,
            Lat = 24.8m,
            Lng = 46.7m,
            CityId = city,
            FullName = "Buyer",
            Name = "Place",
            PhoneCode = "966",
            Phone = Phone(3),
        };
        var (home, noShip, noCity, elsewhere) = (Place(buyer, ships.Id), Place(buyer, none.Id), Place(buyer, null), Place(other, ships.Id));
        db.Addresses.AddRange(home, noShip, noCity, elsewhere);
        await db.SaveChangesAsync(Ct);
        return new Shop(n, buyer, token, s1, s2, v1.Id, v2.Id, v3.Id, pa.Variants[0].Id, home.Id, noShip.Id, noCity.Id, elsewhere.Id);
    }

    /// <summary>Sets the buyer's wallet (login created it, as Laravel's firstOrCreate); null deletes it.</summary>
    private async Task FundAsync(long buyer, decimal? balance)
    {
        await api.SqlAsync($"DELETE FROM wallets WHERE user_id = {buyer}");
        if (balance is { } value)
        {
            await using var db = api.CreateContext();
            db.Wallets.Add(new Wallet { UserId = buyer, Balance = value });
            await db.SaveChangesAsync(Ct);
        }
    }

    /// <summary>Replaces the buyer's cart with these lines.</summary>
    private async Task CartAsync(long buyer, params (long Variant, int Quantity)[] lines)
    {
        await using var db = api.CreateContext();
        await db.Carts.Where(c => c.UserId == buyer).ExecuteDeleteAsync(Ct);
        var cart = new Cart { UserId = buyer };
        foreach (var (variant, quantity) in lines)
        {
            cart.Items.Add(new CartItem { ProviderListingVariantId = variant, Quantity = quantity });
        }

        db.Carts.Add(cart);
        await db.SaveChangesAsync(Ct);
    }

    private async Task<Coupon> CouponAsync(string code, Action<Coupon>? change = null)
    {
        var coupon = new Coupon
        {
            Code = code,
            DiscountType = "percentage",
            DiscountAmount = 10,
            MaxDiscount = 50,
            MaxUsedNum = 5,
            StartAt = DateTime.UtcNow.AddDays(-1),
            EndAt = DateTime.UtcNow.AddDays(1),
        };
        change?.Invoke(coupon);
        await using var db = api.CreateContext();
        db.Coupons.Add(coupon);
        await db.SaveChangesAsync(Ct);
        return coupon;
    }

    /// <summary>Runs <paramref name="body"/> with these settings (null removes one), then restores them.</summary>
    private async Task WithSettingsAsync(Func<Task> body, params (string Key, string? Value)[] values)
    {
        Dictionary<string, string?> before;
        await using (var db = api.CreateContext())
        {
            var keys = values.Select(v => v.Key).ToList();
            before = await db.Settings.Where(s => keys.Contains(s.Key)).ToDictionaryAsync(s => s.Key, s => (string?)s.Value, Ct);
        }

        try
        {
            foreach (var (key, value) in values)
            {
                await api.SettingAsync(key, value);
            }

            await body();
        }
        finally
        {
            foreach (var (key, _) in values)
            {
                await api.SettingAsync(key, before.GetValueOrDefault(key));
            }
        }
    }

    private static (string, string?)[] Baseline(params (string Key, string? Value)[] extra) =>
    [
        .. new (string, string?)[] { ("shipping_on", "city"), ("shipping_price", null), ("vat_percentage", "15"), ("app_percentage", null), ("min_provider_wallet", "0") }
            .Where(b => extra.All(e => e.Key != b.Item1)),
        .. extra,
    ];

    private async Task<JsonNode> PlaceAsync(Shop s, JsonObject body)
    {
        var (status, json) = await api.PostAsync(O, body, s.Token);
        status.Should().Be(HttpStatusCode.OK, json.ToJsonString());
        return json["data"]!;
    }

    private async Task<(HttpStatusCode Status, JsonNode Body)> RefusedAsync(Shop s, JsonObject body) => await api.PostAsync(O, body, s.Token);

    private static JsonObject Pay(long address, string type = "cash", params (string Key, string Value)[] extra)
    {
        var json = new JsonObject { ["address_id"] = address, ["pay_type"] = type };
        foreach (var (key, value) in extra)
        {
            json[key] = value;
        }

        return json;
    }

    /// <summary><c>point2point_distance</c> in km.</summary>
    private static decimal Km(double lat1, double lng1, double lat2, double lng2)
    {
        static double Rad(double d) => d * Math.PI / 180;
        var cosine = (Math.Sin(Rad(lat1)) * Math.Sin(Rad(lat2))) + (Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Cos(Rad(lng1 - lng2)));
        return (decimal)(Math.Acos(Math.Clamp(cosine, -1, 1)) * 180 / Math.PI * 60 * 1.1515 * 1.609344);
    }

    private static decimal R(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    [Fact]
    public async Task Refusals_come_in_Laravels_order()
    {
        var s = await ShopAsync();
        await WithSettingsAsync(async () =>
        {
            async Task<string> Message(JsonObject body)
            {
                var (status, json) = await RefusedAsync(s, body);
                status.Should().Be(HttpStatusCode.UnprocessableEntity, json.ToJsonString());
                return json["message"]!.GetValue<string>();
            }

            (await Message(Pay(s.Home))).Should().Be("cart is empty");
            await using (var db = api.CreateContext())
            {
                db.Carts.Add(new Cart { UserId = s.Buyer });
                await db.SaveChangesAsync(Ct);
            }

            (await Message(Pay(s.Home))).Should().Be("cart is empty", "decision 9: a cart without lines");
            await CartAsync(s.Buyer, (s.V1, 6));
            (await Message(Pay(s.Home))).Should().Be("check the quantity of the products");
            await CartAsync(s.Buyer, (s.V1, 1));
            var off = await CouponAsync("OFF" + s.N, c => c.IsActive = false);
            (await Message(Pay(s.Home, "cash", ("code", off.Code)))).Should().Be("The coupon is not active");
            await FundAsync(s.Buyer, null);
            (await Message(Pay(s.Home, "wallet"))).Should().Be("There is not enough balance", "decision 9: no wallet");
            await FundAsync(s.Buyer, 1);

            (await Message(Pay(s.Home, "wallet"))).Should().Be("There is not enough balance");

            var (invalid, errors) = await RefusedAsync(s, new JsonObject { ["note"] = "x", ["code"] = "nope" + s.N, ["pay_type"] = "bank" });
            (invalid, errors["errors"]!.AsObject().Select(e => e.Key)).Should().Match<(HttpStatusCode, IEnumerable<string>)>(x =>
                x.Item1 == HttpStatusCode.UnprocessableEntity && x.Item2.SequenceEqual(ErrorKeys));
            var listed = Pay(s.Home);
            listed["code"] = new JsonArray("x" + s.N);
            (await RefusedAsync(s, listed)).Body["errors"]!["code"].Should().NotBeNull("an array code is not a coupon");
            (await RefusedAsync(s, Pay(s.Other)))
                .Body["errors"]!["address_id"].Should().NotBeNull("another user's address");

            await api.SqlAsync($"UPDATE providers SET is_open = 0 WHERE user_id = {s.S1}");
            var (_, closed) = await RefusedAsync(s, Pay(s.Home));
            (closed["message"]!.GetValue<string>(), closed.AsObject().Select(e => e.Key)).Should().Match<(string, IEnumerable<string>)>(x =>
                x.Item1 == "store not available now" && x.Item2.SequenceEqual(MessageFirst));
            await api.SqlAsync($"UPDATE providers SET is_open = 1 WHERE user_id = {s.S1}");

            await api.SettingAsync("min_provider_wallet", "100.9");
            var (_, poor) = await RefusedAsync(s, Pay(s.Home));
            (poor["message"]!.GetValue<string>(), poor.AsObject().Select(e => e.Key)).Should().Match<(string, IEnumerable<string>)>(x =>
                x.Item1 == "sorry this provider not available now" && x.Item2.SequenceEqual(DataFirst));
            await using (var db = api.CreateContext())
            {
                (await db.Orders.CountAsync(o => o.UserId == s.Buyer, Ct)).Should().Be(0);
            }
        }, Baseline());
    }

    [Fact]
    public async Task A_multi_store_checkout_is_one_projection_paid_once_from_the_wallet()
    {
        var s = await ShopAsync();
        var coupon = await CouponAsync("TWO" + s.N);
        int staff;
        await FundAsync(s.Buyer, 100);
        await using (var db = api.CreateContext())
        {
            staff = await db.Users.CountAsync(u => u.AccountType == AccountTypes.Staff, Ct);
        }

        await CartAsync(s.Buyer, (s.V1, 2), (s.V2, 1), (s.V3, 1));
        await WithSettingsAsync(async () =>
        {
            var data = await PlaceAsync(s, Pay(s.Home, "wallet", ("code", coupon.Code), ("note", "ring twice")));
            await using var db = api.CreateContext();
            var orders = await db.Orders.Where(o => o.UserId == s.Buyer).OrderBy(o => o.Id).ToListAsync(Ct);
            orders.Select(o => (o.ProviderUserId, o.ItemsTotal, o.Discount, o.ShippingPrice, o.VatPrice, o.Total, o.AppPrice, o.AppPercentage, o.IsPayment))
                .Should().Equal((s.S1, 36m, 3.6m, 5.25m, 5.4m, 43.05m, 0.43m, 0m, "paid"), (s.S2, 30m, 3m, 5.25m, 4.5m, 36.75m, 0.37m, 0m, "paid"));

            var prices = data["price_details"]!;
            (data["id"]!.GetValue<long>(), data["items"]!.AsArray().Count, data["is_payment"]!.GetValue<string>(), data["note"]!.GetValue<string>(),
                    data["address"]!["name"]!.GetValue<string>(), data["order_status"]![0]!["status"]!.GetValue<string>(), data["order_status"]![1]!["status"]!.GetValue<string>())
                .Should().Be((orders[1].Id, 3, "paid", "ring twice", "Place", "in_progress", "waiting"), "decision 1: the representative is the last order");
            (prices["id"]!.GetValue<long>(), prices["coupon_price"]!.GetValue<double>(), prices["vat_price"]!.GetValue<double>(), prices["shipping_price"]!.GetValue<double>(),
                    prices["total_item_price_before_discount"]!.GetValue<double>(), prices["total_price"]!.GetValue<double>(), prices["app_price"]!.GetValue<double>())
                .Should().Be((orders[1].Id, 6.6, 9.9, 10.5, 66d, 79.8, 0.8));
            var first = data["items"]![0]!;
            (first["price"]!.GetValue<double>(), first["main_price"]!.GetValue<double>(), first["have_offer"]!.GetValue<bool>(), first["is_rated"]!.GetValue<long>())
                .Should().Be((8d, 10d, true, 0L));

            var checkout = await db.Checkouts.SingleAsync(c => c.Id == orders[0].CheckoutId, Ct);
            (orders[1].CheckoutId, checkout.RepresentativeOrderId, checkout.Code).Should().Be((checkout.Id, orders[1].Id, (100000 + checkout.Id).ToString(CultureInfo.InvariantCulture)));
            var payment = await db.Payments.Include(p => p.Allocations).SingleAsync(p => p.CheckoutId == checkout.Id, Ct);
            (payment.Method, payment.Scope, payment.Amount).Should().Be(("wallet", "checkout", 79.8m));
            payment.Allocations.Select(a => a.Amount).Order().Should().Equal(Allocated);
            var withdrawal = await db.WalletTransactions.SingleAsync(t => t.UserId == s.Buyer, Ct);
            (withdrawal.Type, withdrawal.Amount, withdrawal.BalanceBefore, withdrawal.BalanceAfter, withdrawal.OrderId, withdrawal.PaymentId)
                .Should().Be(("withdrawal", 79.8m, 100m, 20.2m, orders[1].Id, payment.Id), "decision 2: the checkout total, once");
            (await db.Coupons.Where(c => c.Id == coupon.Id).Select(c => c.NumOfUsed).SingleAsync(Ct), await db.CouponRedemptions.Where(r => r.CheckoutId == checkout.Id).Select(r => r.Discount).SingleAsync(Ct))
                .Should().Be((1, 6.6m), "decision 4: once per checkout");
            (await db.ProviderListingVariants.Where(v => v.Id == s.V1 || v.Id == s.V2 || v.Id == s.V3).OrderBy(v => v.Id).Select(v => v.Quantity).ToListAsync(Ct))
                .Should().Equal(3, 2, 4);
            (await db.ProductVariants.Where(v => v.Id == s.PV1).Select(v => v.Quantity).SingleAsync(Ct)).Should().Be(7, "decision 7: the linked product variant");
            (await db.Carts.AnyAsync(c => c.UserId == s.Buyer, Ct), await db.OrderStatusHistory.CountAsync(h => h.OrderId == orders[0].Id && h.Status == "pending", Ct))
                .Should().Be((false, 1));

            var ids = orders.Select(o => o.Id).ToList();
            var rows = await db.Notifications.Where(x => x.CreatedAt >= DateTime.UtcNow.AddMinutes(-5)).ToListAsync(Ct);
            var mine = rows.Where(x => ids.Any(id => x.Data.Contains($"\"notify_id\":{id}", StringComparison.Ordinal))).ToList();
            mine.Where(x => x.Type.EndsWith("ChangeOrderStatusNotification", StringComparison.Ordinal)).Select(x => x.UserId).Order()
                .Should().Equal(new[] { s.S1, s.S2 }.Order(), "decision 3: every store");
            var management = mine.Where(x => x.Type.EndsWith("ManagementNotification", StringComparison.Ordinal)).ToList();
            management.Should().HaveCount(staff * 2);
            var sender = JsonNode.Parse(JsonNode.Parse(management[0].Data)!["sender_data"]!.GetValue<string>())!;
            (sender["full_name"]!.GetValue<string>(), sender["name"]!.GetValue<string>()).Should().Be(("Checkout " + "519" + (s.N * 10 + 3).ToString("D6", CultureInfo.InvariantCulture),
                "Checkout " + "519" + (s.N * 10 + 3).ToString("D6", CultureInfo.InvariantCulture)));
        }, Baseline());
    }

    [Fact]
    public async Task Shipping_follows_the_settings_city_and_coupon()
    {
        var s = await ShopAsync();
        var km = Km(24.8, 46.7, 24.7, 46.6);
        await api.SqlAsync($"UPDATE provider_listing_variants SET quantity = 50 WHERE id = {s.V2}");
        async Task<Order> PlaceOneAsync(long address, params (string Key, string Value)[] extra)
        {
            await CartAsync(s.Buyer, (s.V2, 1));
            var data = await PlaceAsync(s, Pay(address, "cash", extra));
            await using var db = api.CreateContext();
            return await db.Orders.SingleAsync(o => o.Id == data["id"]!.GetValue<long>(), Ct);
        }

        await WithSettingsAsync(async () =>
        {
            var plain = await PlaceOneAsync(s.Home);
            (plain.Distance, plain.ShippingPrice, plain.VatPercentage, plain.VatPrice, plain.AppPercentage, plain.Notes)
                .Should().Be((R(km), R(km), 1m, 0.2m, 0m, null), "shipping_on unset → distance at 1/km; empty VAT → 1%; empty app → 0");
            plain.AppPrice.Should().Be(R((20 + km + 0.2m) / 100));
        }, Baseline(("shipping_on", ""), ("vat_percentage", ""), ("app_percentage", "")));

        await WithSettingsAsync(async () =>
        {
            var priced = await PlaceOneAsync(s.Home);
            (priced.ShippingPrice, priced.AppPercentage, priced.Total).Should().Be((R(km * 20), 10m, R(20 + (km * 20) + 3)));
            var free = await CouponAsync("FREE" + s.N, c => (c.DiscountType, c.DiscountAmount, c.AdditionOptions) = ("value", 100, "free_shipping"));
            var covered = await PlaceOneAsync(s.Home, ("code", free.Code));
            (covered.ShippingPrice, covered.Discount, covered.Total).Should().Be((0m, 100m, 3m), "a coupon above the items leaves shipping and VAT");
        }, Baseline(("shipping_on", "distance"), ("shipping_price", "20"), ("app_percentage", "10")));

        await WithSettingsAsync(async () =>
        {
            (await PlaceOneAsync(s.Home)).ShippingPrice.Should().Be(5.25m);
            (await PlaceOneAsync(s.NoShip)).ShippingPrice.Should().Be(0m, "decision 6: Laravel 500");
            var nowhere = await PlaceOneAsync(s.NoCity);
            (nowhere.ShippingPrice, nowhere.Distance).Should().Be((0m, 0m));
        }, Baseline());
    }

    [Fact]
    public async Task Races_refuse_instead_of_overselling()
    {
        var s = await ShopAsync();
        var coupon = await CouponAsync("RACE" + s.N);
        await WithSettingsAsync(async () =>
        {
            await CartAsync(s.Buyer, (s.V2, 1));
            async Task<string> RaceAsync(string sql, JsonObject body)
            {
                await api.SqlAsync("DROP TRIGGER IF EXISTS s043_race");
                await api.SqlAsync("CREATE TRIGGER s043_race BEFORE INSERT ON checkouts FOR EACH ROW " + sql);
                try
                {
                    var (status, json) = await RefusedAsync(s, body);
                    status.Should().Be(HttpStatusCode.UnprocessableEntity, json.ToJsonString());
                    return json["message"]!.GetValue<string>();
                }
                finally
                {
                    await api.SqlAsync("DROP TRIGGER IF EXISTS s043_race");
                }
            }

            (await RaceAsync($"UPDATE provider_listing_variants SET quantity = 0 WHERE id = {s.V2}", Pay(s.Home))).Should().Be("check the quantity of the products");
            (await RaceAsync($"UPDATE coupons SET num_of_used = max_used_num WHERE id = {coupon.Id}", Pay(s.Home, "cash", ("code", coupon.Code)))).Should().Be("coupon has expired");

            // The pre-check ignores shipping (items 20 + VAT 3); the payment does not.
            await FundAsync(s.Buyer, 23);

            (await RefusedAsync(s, Pay(s.Home, "wallet"))).Body["message"]!.GetValue<string>().Should().Be("There is not enough balance");
            await using (var db = api.CreateContext())
            {
                (await db.Orders.CountAsync(o => o.UserId == s.Buyer, Ct), await db.Checkouts.CountAsync(c => c.UserId == s.Buyer, Ct),
                        await db.ProviderListingVariants.Where(v => v.Id == s.V2).Select(v => v.Quantity).SingleAsync(Ct),
                        await db.Coupons.Where(c => c.Id == coupon.Id).Select(c => c.NumOfUsed).SingleAsync(Ct),
                        await db.Wallets.Where(w => w.UserId == s.Buyer).Select(w => w.Balance).SingleAsync(Ct), await db.Carts.AnyAsync(c => c.UserId == s.Buyer, Ct))
                    .Should().Be((0, 0, 3, 0, 23m, true), "everything rolled back");
            }
        }, Baseline());
    }

    [Fact]
    public async Task Card_payments_are_recorded_once_and_scoped()
    {
        var s = await ShopAsync();
        var (_, stranger) = await AccountAsync("519" + (s.N * 10 + 5).ToString("D6", CultureInfo.InvariantCulture), true, true, null);
        await WithSettingsAsync(async () =>
        {
            async Task<List<Order>> CardAsync()
            {
                await CartAsync(s.Buyer, (s.V1, 1), (s.V3, 1));
                var data = await PlaceAsync(s, Pay(s.Home, "card"));
                await using var db = api.CreateContext();
                var rep = await db.Orders.SingleAsync(o => o.Id == data["id"]!.GetValue<long>(), Ct);
                return await db.Orders.Where(o => o.CheckoutId == rep.CheckoutId).OrderBy(o => o.Id).ToListAsync(Ct);
            }

            async Task<(HttpStatusCode Status, JsonNode Body)> Confirm(long order, string? reference, string? token = null) =>
                await api.PostAsync($"{O}/{order}/is_payment", reference is null ? new JsonObject() : new JsonObject { ["transactionId"] = reference }, token ?? s.Token);

            async Task<string> Paid(long order)
            {
                await using var db = api.CreateContext();
                return await db.Orders.Where(o => o.Id == order).Select(o => o.IsPayment).SingleAsync(Ct);
            }

            var x = await CardAsync();
            x.Select(o => o.IsPayment).Should().Equal("not_paid", "not_paid");
            (await Confirm(x[1].Id, null)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
            (await Confirm(x[1].Id, "ref-a" + s.N, stranger)).Status.Should().Be(HttpStatusCode.NotFound, "another user's order");
            (await api.PostAsync($"{O}/abc/is_payment", new JsonObject { ["transactionId"] = "r" }, s.Token)).Status.Should().Be(HttpStatusCode.NotFound);

            await using (var db = api.CreateContext())
            {
                db.Ratings.Add(new Rating { OrderId = x[1].Id, UserId = s.Buyer, ProviderUserId = s.S2, ProviderListingVariantId = s.V3, Rate = 4 });
                await db.SaveChangesAsync(Ct);
            }

            var (ok, whole) = await Confirm(x[1].Id, "ref-a" + s.N);
            (ok, whole["message"]!.GetValue<string>(), whole["data"]!["is_payment"]!.GetValue<string>(), whole["data"]!["items"]!.AsArray().Count,
                    whole["data"]!["items"]![0]!["is_rated"]!.GetValue<long>(), whole["data"]!["items"]![0]!["rate"]!.GetValue<long>())
                .Should().Be((HttpStatusCode.OK, "Paid successfully", "paid", 1, 1L, 4L), "the order prints alone; the rating shows");
            (await Paid(x[0].Id)).Should().Be("paid", "decision 8: the representative pays the checkout");
            (await Confirm(x[0].Id, "ref-a" + s.N)).Body["message"]!.GetValue<string>().Should().Be("The order has been paid");
            (await Confirm(x[0].Id, "ref-b" + s.N)).Body["message"]!.GetValue<string>().Should().Be("The order has been paid");

            var y = await CardAsync();
            (await Confirm(y[0].Id, "ref-c" + s.N)).Body["message"]!.GetValue<string>().Should().Be("Paid successfully");
            ((await Paid(y[0].Id)), (await Paid(y[1].Id))).Should().Be(("paid", "not_paid"), "another order pays only itself");
            var (replayed, replay) = await Confirm(y[1].Id, "ref-c" + s.N);
            (replayed, replay["status"]!.GetValue<string>(), await Paid(y[1].Id)).Should().Be((HttpStatusCode.UnprocessableEntity, "fail", "not_paid"), "never moved to a sibling");
            await api.SqlAsync($"UPDATE orders SET status = 'client_cancel' WHERE id = {y[1].Id}");
            (await Confirm(y[1].Id, "ref-d" + s.N)).Status.Should().Be(HttpStatusCode.UnprocessableEntity, "a cancelled order");

            await using (var db = api.CreateContext())
            {
                var payments = await db.Payments.Include(p => p.Allocations).Where(p => p.UserId == s.Buyer && p.Method == "card").OrderBy(p => p.Id).ToListAsync(Ct);
                payments.Select(p => (p.GatewayReference, p.Scope, p.Allocations.Count, p.NeedsReview)).Should().Equal(
                    ("ref-a" + s.N, "checkout", 2, true), ("ref-b" + s.N, "unallocated", 0, true), ("ref-c" + s.N, "order", 1, true), ("ref-d" + s.N, "unallocated", 0, true));
            }

            await CartAsync(s.Buyer, (s.V2, 1));
            var cash = await PlaceAsync(s, Pay(s.Home));
            await api.SqlAsync($"UPDATE orders SET address_id = NULL WHERE id = {cash["id"]}");
            var (_, method) = await Confirm(cash["id"]!.GetValue<long>(), "ref-e" + s.N);
            (method["message"]!.GetValue<string>(), method["data"]!["address"]).Should().Be(("confirm the payment", (JsonNode?)null));
        }, Baseline());
    }

    [Fact]
    [Trait("Category", "Q04")]
    public async Task With_the_tap_key_set_a_card_payment_pays_only_for_a_captured_charge_of_its_amount()
    {
        var s = await ShopAsync();
        var tap = new FakeTap();
        var verified = api.Factory.WithTap(tap);
        var tag = "q04c" + s.N.ToString(CultureInfo.InvariantCulture);
        await api.SqlAsync($"UPDATE provider_listing_variants SET quantity = 50 WHERE id IN ({s.V1}, {s.V3})");
        await WithSettingsAsync(async () =>
        {
            async Task<List<Order>> CardAsync()
            {
                await CartAsync(s.Buyer, (s.V1, 1), (s.V3, 1));
                var data = await PlaceAsync(s, Pay(s.Home, "card"));
                await using var db = api.CreateContext();
                var rep = await db.Orders.SingleAsync(o => o.Id == data["id"]!.GetValue<long>(), Ct);
                return await db.Orders.Where(o => o.CheckoutId == rep.CheckoutId).OrderBy(o => o.Id).ToListAsync(Ct);
            }

            Task<(HttpStatusCode Status, JsonNode Body)> Confirm(long order, string reference) =>
                verified.PostAsync($"{O}/{order}/is_payment", new JsonObject { ["transactionId"] = reference }, s.Token);

            async Task<(string, string)> Paid(List<Order> orders)
            {
                await using var db = api.CreateContext();
                var ids = orders.Select(o => o.Id).ToList();
                var states = await db.Orders.Where(o => ids.Contains(o.Id)).OrderBy(o => o.Id).Select(o => o.IsPayment).ToListAsync(Ct);
                return (states[0], states[1]);
            }

            async Task<List<Payment>> Recorded(string reference)
            {
                await using var db = api.CreateContext();
                return await db.Payments.Include(p => p.Allocations).Where(p => p.GatewayReference == reference).ToListAsync(Ct);
            }

            var x = await CardAsync();
            var (rep, total) = (x[^1], x.Sum(o => o.Total));

            // F114 / E1: the SDK source id the release app sends is no Tap charge → the existing failure answer; nothing paid or kept.
            var (status, body) = await Confirm(rep.Id, "tok_" + tag);
            (status, body["status"]!.GetValue<string>(), body["data"], body["message"]!.GetValue<string>())
                .Should().Be((HttpStatusCode.UnprocessableEntity, "fail", (JsonNode?)null, "The data was not saved, please try again"));
            (await Recorded("tok_" + tag)).Should().BeEmpty();

            tap.Charge("chg_declined_" + tag, "DECLINED", total);
            (await Confirm(rep.Id, "chg_declined_" + tag)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
            (await Recorded("chg_declined_" + tag)).Should().BeEmpty();

            // Captured, but for 1: refused; the 1 Tap took waits, unallocated and flagged, for the accountant.
            tap.Charge("chg_short_" + tag, "CAPTURED", 1);
            (await Confirm(rep.Id, "chg_short_" + tag)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
            (await Recorded("chg_short_" + tag)).Select(p => (p.Scope, p.Amount, p.NeedsReview, p.Allocations.Count)).Should().Equal(("unallocated", 1m, true, 0));
            (await Paid(x)).Should().Be(("not_paid", "not_paid"));

            // The legitimate payment: captured for the checkout total → both orders paid, verified (no review flag), Tap's answer kept.
            tap.Charge("chg_ok_" + tag, "CAPTURED", total);
            (status, body) = await Confirm(rep.Id, "chg_ok_" + tag);
            (status, body["message"]!.GetValue<string>()).Should().Be((HttpStatusCode.OK, "Paid successfully"));
            (await Paid(x)).Should().Be(("paid", "paid"));
            var ok = (await Recorded("chg_ok_" + tag)).Single();
            (ok.Scope, ok.Amount, ok.NeedsReview, ok.Allocations.Count, ok.GatewayResponse!.Contains("first_six", StringComparison.Ordinal))
                .Should().Be(("checkout", total, false, 2, false));

            // The id already used pays nothing else, and Tap is not asked again.
            var y = await CardAsync();
            var asked = tap.Requests.Count;
            (await Confirm(y[^1].Id, "chg_ok_" + tag)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
            tap.Requests.Count.Should().Be(asked);

            // The representative paid later from its own screen (the app charges that order's total): it pays itself only.
            tap.Charge("chg_own_" + tag, "CAPTURED", y[^1].Total);
            (await Confirm(y[^1].Id, "chg_own_" + tag)).Body["message"]!.GetValue<string>().Should().Be("Paid successfully");
            (await Paid(y)).Should().Be(("not_paid", "paid"));
            (await Recorded("chg_own_" + tag)).Single().Scope.Should().Be("order");

            // A new capture for the paid order: answered "prepaid" as before and kept at Tap's amount for the accountant.
            tap.Charge("chg_late_" + tag, "CAPTURED", 5);
            (await Confirm(y[^1].Id, "chg_late_" + tag)).Body["message"]!.GetValue<string>().Should().Be("The order has been paid");
            (await Recorded("chg_late_" + tag)).Select(p => (p.Scope, p.Amount, p.NeedsReview)).Should().Equal(("unallocated", 5m, true));

            // An unknown id for the paid order keeps nothing (no money moved).
            (await Confirm(y[^1].Id, "tok_late_" + tag)).Body["message"]!.GetValue<string>().Should().Be("The order has been paid");
            (await Recorded("tok_late_" + tag)).Should().BeEmpty();
            tap.Requests.Should().OnlyContain(r => r.Auth == "Bearer " + TapTestHost.Key);

            // Without the key (the default host): today's behaviour, any id trusted and flagged.
            (await api.PostAsync($"{O}/{y[0].Id}/is_payment", new JsonObject { ["transactionId"] = "tok_y0_" + tag }, s.Token)).Status.Should().Be(HttpStatusCode.OK);
            ((await Paid(y)), (await Recorded("tok_y0_" + tag)).Single().NeedsReview).Should().Be((("paid", "paid"), true));
        }, Baseline());
    }

    [Fact]
    [Trait("Category", "Q04")]
    public async Task Checkout_charges_the_shipping_the_cart_showed_free_from_the_threshold()
    {
        var s = await ShopAsync();
        await api.SqlAsync($"UPDATE provider_listing_variants SET quantity = 50 WHERE id IN ({s.V1}, {s.V2}, {s.V3})");
        async Task<(decimal CartShipping, List<Order> Orders)> CartThenCheckoutAsync(params (long Variant, int Quantity)[] lines)
        {
            await CartAsync(s.Buyer, lines);
            var (status, cart) = await api.SendAsync(HttpMethod.Get, "/api/client/carts", null, s.Token);
            status.Should().Be(HttpStatusCode.OK, cart.ToJsonString());
            var shown = cart["shipping_price"]!.GetValue<decimal>();
            var data = await PlaceAsync(s, Pay(s.Home));
            await using var db = api.CreateContext();
            var rep = await db.Orders.SingleAsync(o => o.Id == data["id"]!.GetValue<long>(), Ct);
            return (shown, await db.Orders.Where(o => o.CheckoutId == rep.CheckoutId).OrderBy(o => o.Id).ToListAsync(Ct));
        }

        await WithSettingsAsync(async () =>
        {
            // F125: items 20 × 3 + 30 × 2 = 120 ≥ 100 → the cart shows free shipping and both stores' orders now charge none
            // (Laravel's checkout charged 5.25 each).
            var (shown, orders) = await CartThenCheckoutAsync((s.V2, 3), (s.V3, 2));
            shown.Should().Be(0m);
            orders.Select(o => o.ShippingPrice).Should().Equal(0m, 0m);
            orders.Sum(o => o.Total).Should().Be(120m + 18m, "items + 15% VAT, no shipping");

            // Below the threshold nothing changes: the cart shows shipping and the checkout charges it.
            (shown, orders) = await CartThenCheckoutAsync((s.V2, 1), (s.V3, 1));
            shown.Should().BeGreaterThan(0);
            orders.Select(o => o.ShippingPrice).Should().Equal(5.25m, 5.25m);
        }, Baseline(("total_product_for_discount_shipping", "100")));

        await WithSettingsAsync(async () =>
        {
            // No threshold ("0"): shipping is charged at any subtotal, as before.
            var (_, orders) = await CartThenCheckoutAsync((s.V2, 3), (s.V3, 2));
            orders.Select(o => o.ShippingPrice).Should().Equal(5.25m, 5.25m);
        }, Baseline(("total_product_for_discount_shipping", "0")));
    }
}
