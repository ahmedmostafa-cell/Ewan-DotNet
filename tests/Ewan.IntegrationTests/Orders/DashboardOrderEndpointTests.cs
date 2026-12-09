using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Ewan.Application.Identity;
using Ewan.Domain.Model;
using Ewan.Infrastructure.Seeding;
using Ewan.IntegrationTests.Auth;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Orders;

/// <summary>S-046: the dashboard's orders (list, show, delete that keeps orders with money records).</summary>
[Trait("Category", "S046")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class DashboardOrderEndpointTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string Password = "Secret12!";
    private const string O = "/api/client/orders";
    private const string D = "/api/dashboard/orders";
    private static int _sequence = 950;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>S1 (token Seller) sells V1 (10, stock 50, product variant PV1) and V2 (20, stock 50); S2 (token Other) sells V3 (30).</summary>
    private sealed record Shop(int N, long Buyer, string Token, long S1, long S2, long V1, long V2, long V3, long PV1, long P1, long P3, long Home, string Seller,
        string Other);

    private async Task<(long Id, string Token)> AccountAsync(string phone, bool store, bool login)
    {
        await using var db = api.CreateContext();
        var saudi = await db.Countries.FirstAsync(c => c.PhoneCode == "966", Ct);
        var user = new User
        {
            AccountType = AccountTypes.Provider,
            FullName = "Dash " + phone,
            Email = "do" + phone + "@ewan.test",
            PhoneCode = "966",
            Phone = phone,
            Password = LaravelPasswordHasher.Hash(Password),
            IsActive = true,
            PhoneVerifiedAt = DateTime.UtcNow,
            CountryId = saudi.Id,
            Locale = "ar",
            Provider = store ? new Provider { StoreName = "Dash " + phone, PhoneCode = "966", Phone = phone, RegisterCompleteStep = 2, Lat = 24.7m, Lng = 46.6m } : null,
        };
        db.Users.Add(user);
        await db.SaveChangesAsync(Ct);
        db.Wallets.Add(new Wallet { UserId = user.Id, Balance = 100 });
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
            ["device_token"] = "do-" + phone,
            ["type"] = "android",
        });
        return (user.Id, (body["data"]?["token"] ?? body["token"])!.GetValue<string>());
    }

    private async Task<Shop> ShopAsync()
    {
        var n = Interlocked.Increment(ref _sequence);
        string Phone(int k) => "517" + (n * 10 + k).ToString("D6", CultureInfo.InvariantCulture);
        var (s1, seller) = await AccountAsync(Phone(1), true, true);
        var (s2, other) = await AccountAsync(Phone(2), true, true);
        var (buyer, token) = await AccountAsync(Phone(3), false, true);
        await using var db = api.CreateContext();
        Product Make(string name)
        {
            var product = new Product { Code = "DO" + n + name, VerificationStatus = "verified", CreatedAt = DateTime.UtcNow };
            product.Translations.Add(new ProductTranslation { Locale = "en", Name = "Listed " + name, Slug = "do-listed-" + name + n });
            product.Variants.Add(new ProductVariant { Quantity = 9, Price = 10, CreatedAt = DateTime.UtcNow });
            return product;
        }

        var (pa, pb, pc) = (Make("a"), Make("b"), Make("c"));
        db.Products.AddRange(pa, pb, pc);
        await db.SaveChangesAsync(Ct);
        ProviderListingVariant List(long owner, Product p, decimal price)
        {
            var listing = new ProviderListing
            {
                ProviderUserId = owner,
                ProductId = p.Id,
                Variants = { new ProviderListingVariant { ProductVariantId = p.Variants[0].Id, Quantity = 50, Price = price } },
            };
            db.ProviderListings.Add(listing);
            return listing.Variants[0];
        }

        var (v1, v2, v3) = (List(s1, pa, 10), List(s1, pb, 20), List(s2, pc, 30));
        var home = new Address { UserId = buyer, IsDefault = true, Lat = 24.8m, Lng = 46.7m, FullName = "Buyer", Name = "Home", PhoneCode = "966", Phone = Phone(3) };
        db.Addresses.Add(home);
        await db.SaveChangesAsync(Ct);
        return new Shop(n, buyer, token, s1, s2, v1.Id, v2.Id, v3.Id, pa.Variants[0].Id, pa.Id, pc.Id, home.Id, seller, other);
    }

    /// <summary>Places a checkout of these lines through the API and returns its orders, oldest first.</summary>
    private async Task<List<Order>> PlaceAsync(Shop s, string payType, params (long Variant, int Quantity)[] lines)
    {
        await using (var db = api.CreateContext())
        {
            var cart = new Cart { UserId = s.Buyer };
            foreach (var (variant, quantity) in lines)
            {
                cart.Items.Add(new CartItem { ProviderListingVariantId = variant, Quantity = quantity });
            }

            db.Carts.Add(cart);
            await db.SaveChangesAsync(Ct);
        }

        var (status, body) = await api.PostAsync(O, new JsonObject { ["address_id"] = s.Home, ["pay_type"] = payType }, s.Token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        await using var read = api.CreateContext();
        var representative = await read.Orders.SingleAsync(o => o.Id == body["data"]!["id"]!.GetValue<long>(), Ct);
        return await read.Orders.Where(o => o.CheckoutId == representative.CheckoutId).OrderBy(o => o.Id).ToListAsync(Ct);
    }

    private async Task<JsonNode> GetAsync(string path, string token, string locale = "en")
    {
        var (status, body) = await api.SendAsync(HttpMethod.Get, path, null, token, locale);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        return body;
    }

    private static List<long> Ids(JsonNode body) => body["data"]!.AsArray().Select(o => o!["id"]!.GetValue<long>()).ToList();

    private async Task<(HttpStatusCode Status, JsonNode Body)> ChangeAsync(string token, object order, string status, JsonObject? extra = null, string locale = "en")
    {
        var body = extra ?? [];
        body["status"] = status;
        return await api.SendAsync(HttpMethod.Post, "/api/provider/change_status/" + order, body, token, locale);
    }

    private async Task MoveAsync(Shop s, long order, params string[] statuses)
    {
        foreach (var status in statuses)
        {
            var (code, body) = await ChangeAsync(s.Seller, order, status);
            code.Should().Be(HttpStatusCode.OK, status + " " + body.ToJsonString());
        }
    }

    private async Task<string> AdminAsync()
    {
        var (_, body) = await api.PostAsync("/api/dashboard/login", new JsonObject { ["email"] = "superadmin@ewan.test", ["password"] = SimulationSeeder.DemoPassword });
        return body["data"]!["token"]!.GetValue<string>();
    }

    private async Task<decimal> BalanceAsync(long user)
    {
        await using var db = api.CreateContext();
        return await db.Wallets.Where(w => w.UserId == user).Select(w => w.Balance).SingleAsync(Ct);
    }

    [Fact]
    public async Task The_list_filters_every_order_and_prints_its_checkout_code_client_and_provider()
    {
        var s = await ShopAsync();
        var admin = await AdminAsync();
        var both = await PlaceAsync(s, "cash", (s.V1, 1), (s.V3, 1));
        var card = await PlaceAsync(s, "card", (s.V2, 2));
        string code;
        await using (var db = api.CreateContext())
        {
            code = await db.Checkouts.Where(c => c.Id == both[0].CheckoutId).Select(c => c.Code).SingleAsync(Ct);
        }

        var mine = "&user_id=" + s.Buyer;
        var page = await GetAsync(D + "?user_id=" + s.Buyer, admin);
        Ids(page).Should().Equal(card[0].Id, both[1].Id, both[0].Id);
        (page["meta"]!["total"]!.GetValue<long>(), page["status"]!.GetValue<string>()).Should().Be((3L, "success"));
        var top = page["data"]![0]!;
        (top["match_order_code"]!.GetValue<string>().Length, top["client"]!["id"]!.GetValue<long>(), top["provider"]!["id"]!.GetValue<long>(),
                top["provider"]!["number_of_orders"]!.GetValue<long>(), top["pay_type_trans"]!.GetValue<string>(), top["order_status"]!.AsArray().Count,
                top["items"]![0]!.AsObject().ContainsKey("currency"), top["items"]![0]!.AsObject().ContainsKey("is_rated"),
                top["price_details"]!["discount_value"]!.GetValue<double>())
            .Should().Be((6, s.Buyer, s.S1, 2L, "Credit card", 5, false, false, 0d));

        Ids(await GetAsync(D + "?match_order_code=" + code + mine, admin)).Should().Equal([both[1].Id, both[0].Id], "decision 1");
        Ids(await GetAsync(D + "?provider_id=" + s.S2 + mine, admin)).Should().Equal(both[1].Id);
        Ids(await GetAsync(D + "?pay_type=card&status=pending" + mine, admin)).Should().Equal(card[0].Id);
        Ids(await GetAsync(D + "?from_date=2020-01-01&to_date=2020-12-31" + mine, admin)).Should().BeEmpty();
        Ids(await GetAsync(D + "?from_date=2999-01-01" + mine, admin)).Should().HaveCount(3, "decision 2: one date alone filters nothing");
        (await GetAsync(D + "?page=2" + mine, admin))["meta"]!["current_page"]!.GetValue<long>().Should().Be(2);

        var shown = await GetAsync($"{D}/{both[1].Id}", admin, "ar");
        (shown["data"]!["match_order_code"]!.GetValue<string>(), shown["data"]!["provider"]!["id"]!.GetValue<long>(), shown["status"]!.GetValue<string>())
            .Should().Be((code, s.S2, "success"));
        await api.SqlAsync($"UPDATE users SET deleted_at = UTC_TIMESTAMP() WHERE id IN ({s.Buyer}, {s.S2})");
        var gone = await GetAsync($"{D}/{both[1].Id}", admin);
        (gone["data"]!["client"], gone["data"]!["provider"]).Should().Be(((JsonNode?)null, (JsonNode?)null), "deleted people print null");
        await api.SqlAsync($"UPDATE users SET deleted_at = NULL WHERE id IN ({s.Buyer}, {s.S2})");
        (await api.SendAsync(HttpMethod.Get, $"{D}/abc", null, admin)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendAsync(HttpMethod.Get, $"{D}/999999999", null, admin)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendAsync(HttpMethod.Get, D, null, s.Seller)).Status.Should().NotBe(HttpStatusCode.OK, "a provider token is not staff");
    }

    [Fact]
    public async Task Deleting_keeps_orders_with_money_records_and_restocks_active_ones()
    {
        var s = await ShopAsync();
        var admin = await AdminAsync();
        var pending = (await PlaceAsync(s, "cash", (s.V1, 3)))[0];
        async Task<(HttpStatusCode Status, string Body)> DeleteAsync(long id)
        {
            var (status, body) = await api.SendAsync(HttpMethod.Delete, $"{D}/{id}", null, admin);
            return (status, body.ToJsonString());
        }

        (await DeleteAsync(pending.Id)).Should().Be((HttpStatusCode.OK, """{"status":"success","data":null,"messages":"deleted successfully"}"""));
        await using (var db = api.CreateContext())
        {
            (await db.Orders.AnyAsync(o => o.Id == pending.Id, Ct), await db.OrderItems.AnyAsync(i => i.OrderId == pending.Id, Ct),
                    await db.OrderStatusHistory.AnyAsync(h => h.OrderId == pending.Id, Ct),
                    await db.Checkouts.Where(c => c.Id == pending.CheckoutId).Select(c => c.RepresentativeOrderId).SingleAsync(Ct),
                    await db.ProviderListingVariants.Where(v => v.Id == s.V1).Select(v => v.Quantity).SingleAsync(Ct),
                    await db.ProductVariants.Where(v => v.Id == s.PV1).Select(v => v.Quantity).SingleAsync(Ct))
                .Should().Be((false, false, false, (long?)null, 50, 9), "decision 3: an active order gives its stock back");
        }

        // A cancelled order already restocked: deleting it moves no stock.
        var cancelled = (await PlaceAsync(s, "cash", (s.V1, 2)))[0];
        await using (var db = api.CreateContext())
        {
            // The cancel pushes to the seller's devices; tests have no Firebase credentials.
            await db.Devices.Where(d => d.UserId == s.S1).ExecuteDeleteAsync(Ct);
        }

        (await api.PostAsync($"{O}/cancel_order/{cancelled.Id}", new JsonObject { ["status"] = "client_cancel", ["rejected_reason"] = "no" }, s.Token)).Status
            .Should().Be(HttpStatusCode.OK);
        (await DeleteAsync(cancelled.Id)).Status.Should().Be(HttpStatusCode.OK);
        await using (var db = api.CreateContext())
        {
            (await db.ProviderListingVariants.Where(v => v.Id == s.V1).Select(v => v.Quantity).SingleAsync(Ct)).Should().Be(50);
        }

        // A paid order and a rated one stay, with Laravel's failure body.
        var wallet = (await PlaceAsync(s, "wallet", (s.V2, 1)))[0];
        var rated = (await PlaceAsync(s, "cash", (s.V2, 1)))[0];
        await using (var db = api.CreateContext())
        {
            db.Ratings.Add(new Rating { OrderId = rated.Id, UserId = s.Buyer, ProviderUserId = s.S1, ProviderListingVariantId = s.V2, Rate = 5 });
            await db.SaveChangesAsync(Ct);
        }

        foreach (var kept in new[] { wallet.Id, rated.Id })
        {
            var (status, body) = await api.SendAsync(HttpMethod.Delete, $"{D}/{kept}", null, admin);
            (status, body["status"]!.GetValue<string>(), body["data"], body["messages"]!.GetValue<string>())
                .Should().Be((HttpStatusCode.UnprocessableEntity, "fail", (JsonNode?)null, "The data was not saved, please try again"), "decision 3; Q-03 (F403) English line");
        }

        await using (var db = api.CreateContext())
        {
            (await db.Orders.CountAsync(o => o.Id == wallet.Id || o.Id == rated.Id, Ct)).Should().Be(2);
        }

        (await api.SendAsync(HttpMethod.Delete, $"{D}/999999999", null, admin)).Status.Should().Be(HttpStatusCode.NotFound);
    }
}
