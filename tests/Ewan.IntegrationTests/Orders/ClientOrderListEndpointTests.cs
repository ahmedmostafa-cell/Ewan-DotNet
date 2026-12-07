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

/// <summary>S-044: the client's orders (list, show, cancel with refunds) and the dashboard client's orders.</summary>
[Trait("Category", "S044")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class ClientOrderListEndpointTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string Password = "Secret12!";
    private const string O = "/api/client/orders";
    private static int _sequence = 800;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>S1 (a store) sells V1 (10, stock 50, product variant PV1) and V2 (20, stock 50); S2 sells V3 (30, stock 50).</summary>
    private sealed record Shop(int N, long Buyer, string Token, long S1, long S2, long V1, long V2, long V3, long PV1, long P1, long P3, long Home);

    private async Task<(long Id, string Token)> AccountAsync(string phone, bool store, bool login)
    {
        await using var db = api.CreateContext();
        var saudi = await db.Countries.FirstAsync(c => c.PhoneCode == "966", Ct);
        var user = new User
        {
            AccountType = AccountTypes.Provider,
            FullName = "Orders " + phone,
            Email = "ol" + phone + "@ewan.test",
            PhoneCode = "966",
            Phone = phone,
            Password = LaravelPasswordHasher.Hash(Password),
            IsActive = true,
            PhoneVerifiedAt = DateTime.UtcNow,
            CountryId = saudi.Id,
            Locale = "ar",
            Provider = store ? new Provider { StoreName = "Orders " + phone, PhoneCode = "966", Phone = phone, RegisterCompleteStep = 2, Lat = 24.7m, Lng = 46.6m } : null,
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
            ["device_token"] = "ol-" + phone,
            ["type"] = "android",
        });
        return (user.Id, (body["data"]?["token"] ?? body["token"])!.GetValue<string>());
    }

    private async Task<Shop> ShopAsync()
    {
        var n = Interlocked.Increment(ref _sequence);
        string Phone(int k) => "518" + (n * 10 + k).ToString("D6", CultureInfo.InvariantCulture);
        var (s1, _) = await AccountAsync(Phone(1), true, false);
        var (s2, _) = await AccountAsync(Phone(2), false, false);
        var (buyer, token) = await AccountAsync(Phone(3), false, true);
        await using var db = api.CreateContext();
        Product Make(string name)
        {
            var product = new Product { Code = "L" + n + name, VerificationStatus = "verified", CreatedAt = DateTime.UtcNow };
            product.Translations.Add(new ProductTranslation { Locale = "en", Name = "Listed " + name, Slug = "listed-" + name + n });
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
        return new Shop(n, buyer, token, s1, s2, v1.Id, v2.Id, v3.Id, pa.Variants[0].Id, pa.Id, pc.Id, home.Id);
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

    private async Task<(HttpStatusCode Status, JsonNode Body)> CancelAsync(Shop s, long order, JsonObject body, string? token = null) =>
        await api.PostAsync($"{O}/cancel_order/{order}", body, token ?? s.Token);

    private static JsonObject Reason(string text) => new() { ["status"] = "client_cancel", ["rejected_reason"] = text };

    private async Task<string> AdminAsync()
    {
        var (_, body) = await api.PostAsync("/api/dashboard/login", new JsonObject { ["email"] = "superadmin@ewan.test", ["password"] = SimulationSeeder.DemoPassword });
        return body["data"]!["token"]!.GetValue<string>();
    }

    [Fact]
    public async Task The_list_filters_the_users_orders_newest_first_with_their_first_images()
    {
        var s = await ShopAsync();
        var two = await PlaceAsync(s, "cash", (s.V1, 1), (s.V3, 1));
        var one = await PlaceAsync(s, "cash", (s.V2, 1), (s.V1, 2));
        await using (var db = api.CreateContext())
        {
            db.ProductImages.AddRange(
                new ProductImage { ProductId = s.P3, Option = "product", File = "c2.png" },
                new ProductImage { ProductId = s.P1, Option = "product", File = "a1.png" },
                new ProductImage { ProductId = s.P3, Option = "product", File = "c3.png" });
            db.Returns.Add(new OrderReturn { OrderId = two[0].Id, UserId = s.Buyer });
            await db.SaveChangesAsync(Ct);
        }

        var all = await GetAsync(O, s.Token);
        Ids(all).Should().Equal(one[0].Id, two[1].Id, two[0].Id);
        var first = all["data"]![0]!;
        (first["status"]!.GetValue<string>(), first["total_price"]!.GetValue<double>(), first["item_returned"]!.GetValue<long>(), first["created_at"]!.GetValue<string>())
            .Should().Be(("pending", (double)one[0].Total, 0L, TimeZoneInfo.ConvertTimeFromUtc(one[0].CreatedAt, TimeZoneInfo.FindSystemTimeZoneById("Asia/Riyadh"))
                .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        first["media"]!.AsArray().Select(m => m!["image"]!.GetValue<string>()).Should().ContainSingle().Which.Should().EndWith("a1.png", "V2's product has none");
        all["data"]![1]!["media"]!.AsArray().Select(m => m!["image"]!.GetValue<string>()).Should().ContainSingle().Which.Should().EndWith("c2.png");
        all["available_status"]!.AsArray().Select(a => a!["key"]!.GetValue<string>()).Should().HaveCount(8);

        Ids(await GetAsync(O + "?status=returned", s.Token)).Should().Equal(two[0].Id);
        Ids(await GetAsync(O + "?status=pending&provider_id=" + s.S2, s.Token)).Should().Equal(two[1].Id);
        Ids(await GetAsync(O + "?status=0", s.Token)).Should().HaveCount(3);
        Ids(await GetAsync(O + "?from_date=2020-01-01", s.Token)).Should().HaveCount(3);
        Ids(await GetAsync(O + "?from_date=2020-01-01&to_date=2020-12-31", s.Token)).Should().BeEmpty();
        Ids(await GetAsync(O + "?from_date=garbage", s.Token)).Should().HaveCount(3, "MySQL reads it as 0000-00-00");
        Ids(await GetAsync(O + "?from_date=2020-01-01&to_date=garbage", s.Token)).Should().BeEmpty();
        Ids(await GetAsync(O + "?page=2", s.Token)).Should().BeEmpty();

        await api.SqlAsync($"UPDATE products SET deleted_at = UTC_TIMESTAMP() WHERE id = {s.P1}");
        (await GetAsync(O, s.Token))["data"]![0]!["media"]!.AsArray().Should().BeEmpty("a gone product adds no image");
        await api.SqlAsync($"UPDATE products SET deleted_at = NULL WHERE id = {s.P1}");

        var shown = await GetAsync($"{O}/{two[0].Id}", s.Token);
        (shown["data"]!["id"]!.GetValue<long>(), shown["data"]!["items"]!.AsArray().Count).Should().Be((two[0].Id, 1), "decision 3: the order alone");
        var (_, stranger) = await AccountAsync("518" + (s.N * 10 + 5).ToString("D6", CultureInfo.InvariantCulture), false, true);
        (await api.SendAsync(HttpMethod.Get, $"{O}/{two[0].Id}", null, stranger)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendAsync(HttpMethod.Get, $"{O}/abc", null, s.Token)).Status.Should().Be(HttpStatusCode.NotFound);
        Ids(await GetAsync(O, stranger)).Should().BeEmpty();
    }

    [Fact]
    public async Task Cancelling_returns_the_stock_and_refunds_only_what_was_captured()
    {
        var s = await ShopAsync();
        var paid = await PlaceAsync(s, "wallet", (s.V1, 2), (s.V3, 1));
        decimal Balance(Ewan.Infrastructure.Data.AppDbContext db) => db.Wallets.Where(w => w.UserId == s.Buyer).Select(w => w.Balance).Single();
        decimal before;
        await using (var db = api.CreateContext())
        {
            before = Balance(db);
        }

        var (ok, body) = await CancelAsync(s, paid[0].Id, Reason("changed my mind"));
        (ok, body["status"]!.GetValue<string>(), body["message"]!.GetValue<string>(), body["data"]!["status"]!.GetValue<string>(),
                body["data"]!["provider_reject_reason"]!.GetValue<string>(), body["data"]!["user_cancel_reason"])
            .Should().Be((HttpStatusCode.OK, "success", "order canceled by client", "client_cancel", "changed my mind", (JsonNode?)null));
        await using (var db = api.CreateContext())
        {
            Balance(db).Should().Be(before + paid[0].Total, "decision 4: that order's captured allocation");
            var refund = await db.Refunds.SingleAsync(r => r.OrderId == paid[0].Id, Ct);
            (refund.Amount, refund.Status, refund.OperationKey).Should().Be((paid[0].Total, "succeeded", $"client_cancel:{paid[0].Id}:{refund.PaymentAllocationId}"));
            var credit = await db.WalletTransactions.SingleAsync(t => t.UserId == s.Buyer && t.Type == "charge", Ct);
            (credit.Amount, credit.BalanceAfter - credit.BalanceBefore, credit.OrderId).Should().Be((paid[0].Total, paid[0].Total, paid[0].Id));
            (await db.ProviderListingVariants.Where(v => v.Id == s.V1).Select(v => v.Quantity).SingleAsync(Ct),
                    await db.ProductVariants.Where(v => v.Id == s.PV1).Select(v => v.Quantity).SingleAsync(Ct),
                    await db.Orders.Where(o => o.Id == paid[1].Id).Select(o => o.Status).SingleAsync(Ct),
                    await db.OrderStatusHistory.CountAsync(h => h.OrderId == paid[0].Id && h.Status == "client_cancel", Ct))
                .Should().Be((50, 9, "pending", 1), "stock back to both variants; the sibling order stays");
            var notice = await db.Notifications.Where(x => x.UserId == s.S1).OrderByDescending(x => x.CreatedAt).FirstAsync(Ct);
            (notice.Type.EndsWith("ChangeOrderStatusNotification", StringComparison.Ordinal), notice.Data.Contains("\"notify_status\":\"client_cancel\"", StringComparison.Ordinal))
                .Should().Be((true, true));
        }

        (await CancelAsync(s, paid[0].Id, Reason("again"))).Status.Should().Be(HttpStatusCode.NotFound, "no longer pending");
        Ids(await GetAsync(O + "?status=canceled", s.Token)).Should().Equal(paid[0].Id);

        // An unpaid card order and a cash order refund nothing (Laravel credited the card total).
        var card = await PlaceAsync(s, "card", (s.V2, 1));
        var cash = await PlaceAsync(s, "cash", (s.V2, 1));
        var reason = await AddReasonAsync();
        await using (var db = api.CreateContext())
        {
            // An attempt never captured is not money to give back.
            var attempt = new Payment { Purpose = "order", OrderId = cash[0].Id, UserId = s.Buyer, Method = "card", Amount = 5, Status = "initiated", IdempotencyKey = "ol-try-" + s.N };
            attempt.Allocations.Add(new PaymentAllocation { OrderId = cash[0].Id, Amount = 5 });
            db.Payments.Add(attempt);
            await db.SaveChangesAsync(Ct);
        }

        (await CancelAsync(s, card[0].Id, new JsonObject { ["status"] = "client_cancel", ["reject_reason_id"] = reason })).Status.Should().Be(HttpStatusCode.OK);
        (await CancelAsync(s, cash[0].Id, Reason("by cash"))).Status.Should().Be(HttpStatusCode.OK);
        await using (var db = api.CreateContext())
        {
            (await db.Orders.Where(o => o.Id == card[0].Id).Select(o => new { o.RejectReasonId, o.RejectReason }).SingleAsync(Ct))
                .Should().BeEquivalentTo(new { RejectReasonId = (long?)reason, RejectReason = (string?)null });
            (await db.Refunds.CountAsync(r => r.OrderId == card[0].Id || r.OrderId == cash[0].Id, Ct), Balance(db)).Should().Be((0, before + paid[0].Total));
        }

        // A paid card order is refunded its allocation, into a wallet created when missing.
        var paidCard = await PlaceAsync(s, "card", (s.V2, 1));
        (await api.PostAsync($"{O}/{paidCard[0].Id}/is_payment", new JsonObject { ["transactionId"] = "ol-" + s.N }, s.Token)).Status.Should().Be(HttpStatusCode.OK);
        await api.SqlAsync($"DELETE FROM wallet_transactions WHERE user_id = {s.Buyer}");
        await api.SqlAsync($"DELETE FROM wallets WHERE user_id = {s.Buyer}");
        (await CancelAsync(s, paidCard[0].Id, Reason("card back"))).Status.Should().Be(HttpStatusCode.OK);
        await using (var db = api.CreateContext())
        {
            Balance(db).Should().Be(paidCard[0].Total);
        }
    }

    [Fact]
    public async Task Cancel_requests_are_validated_like_laravels_change_status_request()
    {
        var s = await ShopAsync();
        var order = (await PlaceAsync(s, "cash", (s.V2, 1)))[0];
        async Task<IEnumerable<string>> Errors(JsonObject body)
        {
            var (status, json) = await CancelAsync(s, order.Id, body);
            status.Should().Be(HttpStatusCode.UnprocessableEntity, json.ToJsonString());
            return json["errors"]!.AsObject().Select(e => e.Key);
        }

        (await Errors([])).Should().Equal("status");
        (await Errors(new JsonObject { ["status"] = "bogus" })).Should().Equal("status");
        (await Errors(new JsonObject { ["status"] = "client_cancel" })).Should().Equal("rejected_reason", "reject_reason_id");
        (await Errors(new JsonObject { ["status"] = "provider_reject", ["rejected_reason"] = "x" })).Should().Equal("rejected_reason");
        (await Errors(new JsonObject { ["status"] = "client_cancel", ["reject_reason_id"] = 999999 })).Should().Equal("reject_reason_id");
        foreach (var other in new[] { "preparing", "provider_cancel" })
        {
            var (status, json) = await CancelAsync(s, order.Id, new JsonObject { ["status"] = other });
            (status, json.ToJsonString()).Should().Be((HttpStatusCode.OK, """{"status":"fail","data":null,"message":""}"""), "only client_cancel acts");
        }

        var (_, stranger) = await AccountAsync("518" + (s.N * 10 + 6).ToString("D6", CultureInfo.InvariantCulture), false, true);
        (await CancelAsync(s, order.Id, Reason("not mine"), stranger)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.PostAsync($"{O}/cancel_order/abc", Reason("no id"), s.Token)).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_dashboard_lists_a_clients_orders_with_the_unfiltered_profit()
    {
        var s = await ShopAsync();
        var admin = await AdminAsync();
        var cash = await PlaceAsync(s, "cash", (s.V1, 1), (s.V3, 1));
        var card = await PlaceAsync(s, "card", (s.V2, 1));
        (await CancelAsync(s, cash[1].Id, Reason("one less"))).Status.Should().Be(HttpStatusCode.OK);
        var D = "/api/dashboard/client_orders/" + s.Buyer;

        var page = await GetAsync(D, admin);
        Ids(page).Should().Equal(card[0].Id, cash[1].Id, cash[0].Id);
        (page["meta"]!["total"]!.GetValue<long>(), page["profit"]!.GetValue<double>(), page["status"]!.GetValue<string>())
            .Should().Be((3L, (double)(cash[0].AppPrice + cash[1].AppPrice + card[0].AppPrice), "success"));
        page["data"]![0]!["items"]![0]!["is_rated"]!.GetValue<long>().Should().Be(0);
        Ids(await GetAsync(D + "?pay_type=card", admin)).Should().Equal(card[0].Id);
        var cancelled = await GetAsync(D + "?status=client_cancel", admin);
        Ids(cancelled).Should().Equal(cash[1].Id);
        cancelled["profit"]!.GetValue<double>().Should().Be(page["profit"]!.GetValue<double>(), "decision 8");
        Ids(await GetAsync(D + "?user_id=" + s.Buyer + "&provider_id=" + s.S2, admin)).Should().Equal(cash[1].Id);
        Ids(await GetAsync(D + "?user_id=1", admin)).Should().BeEmpty();
        Ids(await GetAsync(D + "?from_date=2020-01-01&to_date=2020-01-02", admin)).Should().BeEmpty();
        (await GetAsync(D + "?page=2", admin))["meta"]!["current_page"]!.GetValue<long>().Should().Be(2);
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/client_orders/999999", null, admin)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendAsync(HttpMethod.Get, D, null, s.Token)).Status.Should().NotBe(HttpStatusCode.OK, "a client token is not staff");
    }

    private async Task<long> AddReasonAsync()
    {
        await using var db = api.CreateContext();
        var reason = new RejectReason { Type = "client" };
        db.RejectReasons.Add(reason);
        await db.SaveChangesAsync(Ct);
        return reason.Id;
    }
}
