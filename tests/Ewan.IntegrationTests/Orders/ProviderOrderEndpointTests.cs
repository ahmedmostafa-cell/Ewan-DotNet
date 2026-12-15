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

/// <summary>S-045: the provider's orders (list, show, status changes with refunds and vendor earnings) and the dashboard provider's orders.</summary>
[Trait("Category", "S045")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class ProviderOrderEndpointTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string Password = "Secret12!";
    private const string O = "/api/client/orders";
    private const string PO = "/api/provider/orders";
    private static int _sequence = 900;
    /// <summary>F-03 decision 6 (E8/F222): every step the order went through is done, the store's included.</summary>
    private static readonly string[] Timeline = ["done", "done", "done", "done", "in_progress", "waiting", "waiting", "waiting", "waiting"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// S1 (a store, token Seller) sells V1 (10, stock 50, product variant PV1) and V2 (20, stock 50); S2 (token Other) sells V3 (30).
    /// </summary>
    private sealed record Shop(int N, long Buyer, string Token, long S1, long S2, long V1, long V2, long V3, long PV1, long P1, long P3, long Home, string Seller,
        string Other);

    private async Task<(long Id, string Token)> AccountAsync(string phone, bool store, bool login)
    {
        await using var db = api.CreateContext();
        var saudi = await db.Countries.FirstAsync(c => c.PhoneCode == "966", Ct);
        var user = new User
        {
            AccountType = AccountTypes.Provider,
            FullName = "Seller " + phone,
            Email = "po" + phone + "@ewan.test",
            PhoneCode = "966",
            Phone = phone,
            Password = LaravelPasswordHasher.Hash(Password),
            IsActive = true,
            PhoneVerifiedAt = DateTime.UtcNow,
            CountryId = saudi.Id,
            Locale = "ar",
            Provider = store ? new Provider { StoreName = "Seller " + phone, PhoneCode = "966", Phone = phone, RegisterCompleteStep = 2, Lat = 24.7m, Lng = 46.6m } : null,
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
            ["device_token"] = "po-" + phone,
            ["type"] = "android",
        });
        return (user.Id, (body["data"]?["token"] ?? body["token"])!.GetValue<string>());
    }

    private async Task<Shop> ShopAsync()
    {
        var n = Interlocked.Increment(ref _sequence);
        string Phone(int k) => "519" + (n * 10 + k).ToString("D6", CultureInfo.InvariantCulture);
        var (s1, seller) = await AccountAsync(Phone(1), true, true);
        var (s2, other) = await AccountAsync(Phone(2), true, true);
        var (buyer, token) = await AccountAsync(Phone(3), false, true);
        await using var db = api.CreateContext();
        Product Make(string name)
        {
            var product = new Product { Code = "PO" + n + name, VerificationStatus = "verified", CreatedAt = DateTime.UtcNow };
            product.Translations.Add(new ProductTranslation { Locale = "en", Name = "Listed " + name, Slug = "po-listed-" + name + n });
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
    public async Task The_list_shows_the_providers_own_orders_with_their_client()
    {
        var s = await ShopAsync();
        var first = await PlaceAsync(s, "cash", (s.V1, 1), (s.V3, 1));
        var second = await PlaceAsync(s, "card", (s.V2, 2));
        await using (var db = api.CreateContext())
        {
            db.Returns.Add(new OrderReturn { OrderId = first[0].Id, UserId = s.Buyer });
            await db.SaveChangesAsync(Ct);
        }

        var all = await GetAsync(PO, s.Seller);
        Ids(all).Should().Equal(second[0].Id, first[0].Id);
        var top = all["data"]![0]!;
        (top["pay_type_trans"]!.GetValue<string>(), top["client"]!["id"]!.GetValue<long>(), top["client"]!["number_of_orders"]!.GetValue<long>(),
                top["items"]![0]!.AsObject().ContainsKey("is_rated"), top["order_status"]![0]!["status"]!.GetValue<string>())
            .Should().Be(("Credit card", s.Buyer, 0L, false, "in_progress"), "the buyer account is a provider: its orders as provider count");
        all["available_status"]!.AsArray().Should().HaveCount(8);
        (await GetAsync(PO, s.Seller, "ar"))["data"]![0]!["pay_type_trans"]!.GetValue<string>().Should().NotStartWith("api.");

        Ids(await GetAsync(PO + "?status=returned", s.Seller)).Should().Equal(first[0].Id);
        Ids(await GetAsync(PO + "?status=pending&pay_type=cash", s.Seller)).Should().Equal(first[0].Id);
        Ids(await GetAsync(PO + "?status=canceled", s.Seller)).Should().BeEmpty();
        Ids(await GetAsync(PO + "?user_id=" + s.Buyer, s.Seller)).Should().HaveCount(2);
        Ids(await GetAsync(PO + "?user_id=1", s.Seller)).Should().BeEmpty();
        Ids(await GetAsync(PO + "?from_date=2020-01-01&to_date=2020-12-31", s.Seller)).Should().BeEmpty();
        Ids(await GetAsync(PO + "?page=2", s.Seller)).Should().BeEmpty();
        Ids(await GetAsync(PO, s.Other)).Should().Equal(first[1].Id);

        await api.SqlAsync($"UPDATE orders SET user_id = {s.S2} WHERE id = {first[0].Id}");
        (await GetAsync($"{PO}/{first[0].Id}", s.Seller))["data"]!["client"]!["number_of_orders"]!.GetValue<long>()
            .Should().Be(1, "a provider client counts its orders as provider");
        await api.SqlAsync($"UPDATE orders SET user_id = {s.Buyer} WHERE id = {first[0].Id}");
        await api.SqlAsync($"UPDATE users SET account_type = 'client' WHERE id = {s.Buyer}");
        (await GetAsync($"{PO}/{first[0].Id}", s.Seller))["data"]!["client"]!["number_of_orders"]!.GetValue<long>().Should().Be(3, "a client's orders count");
        await api.SqlAsync($"UPDATE users SET deleted_at = UTC_TIMESTAMP() WHERE id = {s.Buyer}");
        (await GetAsync($"{PO}/{first[0].Id}", s.Seller))["data"]!["client"].Should().BeNull("a gone client prints null");
        await api.SqlAsync($"UPDATE users SET deleted_at = NULL WHERE id = {s.Buyer}");

        (await api.SendAsync(HttpMethod.Get, $"{PO}/{first[1].Id}", null, s.Seller)).Status.Should().Be(HttpStatusCode.NotFound, "S2's order");
        (await api.SendAsync(HttpMethod.Get, $"{PO}/abc", null, s.Seller)).Status.Should().Be(HttpStatusCode.NotFound);
        foreach (var (method, path) in new[] { (HttpMethod.Post, PO), (HttpMethod.Put, $"{PO}/{first[0].Id}"), (HttpMethod.Patch, $"{PO}/{first[0].Id}"), (HttpMethod.Delete, $"{PO}/{first[0].Id}") })
        {
            var (status, body) = await api.SendAsync(method, path, new JsonObject(), s.Seller);
            (status, body.ToJsonString()).Should().Be((HttpStatusCode.InternalServerError, """{"message":"Server Error"}"""), "decision 8");
            (await api.SendAsync(method, path, new JsonObject(), null)).Status.Should().Be(HttpStatusCode.Unauthorized);
        }
    }

    [Fact]
    public async Task Delivery_posts_the_vendor_earnings_once_and_marks_the_order_paid()
    {
        var s = await ShopAsync();
        var order = (await PlaceAsync(s, "cash", (s.V1, 2), (s.V2, 1)))[0];
        var walletBefore = await BalanceAsync(s.S1);

        (await ChangeAsync(s.Seller, order.Id, "exit_from_the_store")).Status.Should().Be(HttpStatusCode.NotFound, "decision 1: not preparing");
        (await ChangeAsync(s.Seller, order.Id, "finished")).Status.Should().Be(HttpStatusCode.NotFound);
        (await ChangeAsync(s.Other, order.Id, "preparing")).Status.Should().Be(HttpStatusCode.NotFound, "decision 1: another provider's order");
        (await ChangeAsync(s.Seller, "abc", "preparing")).Status.Should().Be(HttpStatusCode.NotFound);

        var (ok, accepted) = await ChangeAsync(s.Seller, order.Id, "preparing", locale: "ar");
        (ok, accepted["status"]!.GetValue<string>(), accepted["data"]!["status"]!.GetValue<string>(), accepted["message"]!.GetValue<string>())
            .Should().Be((HttpStatusCode.OK, "success", "preparing", "تم قبول الطلب"));
        var (_, left) = await ChangeAsync(s.Seller, order.Id, "exit_from_the_store");
        (left["message"]!.GetValue<string>(), left["data"]!["icon"]).Should().Be(("order in the way", (JsonNode?)null), "Laravel's message");
        await MoveAsync(s, order.Id, "in_the_way");
        var (_, delivered) = await ChangeAsync(s.Seller, order.Id, "delivered");
        (delivered["data"]!["is_payment"]!.GetValue<string>(), delivered["message"]!.GetValue<string>()).Should().Be(("paid", "order delivered"));
        delivered["data"]!["order_status"]!.AsArray().Select(x => x!["status"]!.GetValue<string>()).Should()
            .Equal(Timeline, "F-03 decision 6: the store's steps are done too");
        (await ChangeAsync(s.Seller, order.Id, "delivered")).Status.Should().Be(HttpStatusCode.NotFound, "once");
        var (_, finished) = await ChangeAsync(s.Seller, order.Id, "finished");
        finished["message"]!.GetValue<string>().Should().Be("order finished");
        (await ChangeAsync(s.Seller, order.Id, "provider_cancel", new JsonObject { ["rejected_reason"] = "too late" })).Status.Should().Be(HttpStatusCode.NotFound);

        await using (var db = api.CreateContext())
        {
            var saved = await db.Orders.SingleAsync(o => o.Id == order.Id, Ct);
            (saved.Status, saved.IsPayment, saved.DeliveredAt.HasValue).Should().Be(("finished", "paid", true));
            var ledger = await db.VendorLedgerEntries.Where(e => e.OrderId == order.Id).OrderBy(e => e.Id).Select(e => new { e.ProviderUserId, e.Type, e.Amount, e.SourceKey })
                .ToListAsync(Ct);
            ledger.Should().BeEquivalentTo(
                new[]
                {
                    new { ProviderUserId = s.S1, Type = "sale", Amount = order.ItemsTotal, SourceKey = $"order:{order.Id}:sale" },
                    new { ProviderUserId = s.S1, Type = "commission", Amount = -Math.Round(order.AppPercentage * order.ItemsTotal / 100, 2, MidpointRounding.AwayFromZero),
                        SourceKey = $"order:{order.Id}:commission" },
                }, o => o.WithStrictOrdering(), "decision 3");
            (await db.OrderStatusHistory.Where(h => h.OrderId == order.Id).OrderBy(h => h.Id).Select(h => h.Status).ToListAsync(Ct))
                .Should().Equal("pending", "preparing", "exit_from_the_store", "in_the_way", "delivered", "finished");
            var notices = await db.Notifications.Where(x => x.UserId == s.Buyer).OrderBy(x => x.Id).Select(x => x.Data).ToListAsync(Ct);
            notices.Should().HaveCount(5).And.AllSatisfy(d => d.Should().Contain("\"notify_type\":\"provider\""));
            notices[^1].Should().Contain("\"notify_status\":\"finished\"");
        }

        (await BalanceAsync(s.S1)).Should().Be(walletBefore, "decision 3: earnings are the ledger's, not the wallet's");

        // A delivery agent's order is the client's to confirm (decision 2); delivery may skip steps forward.
        var agentOrder = (await PlaceAsync(s, "cash", (s.V1, 1)))[0];
        await using (var db = api.CreateContext())
        {
            var agent = new DeliveryAgent { Name = "Agent " + s.N, Phone = "5" + s.N };
            db.DeliveryAgents.Add(agent);
            await db.SaveChangesAsync(Ct);
            await db.Orders.Where(o => o.Id == agentOrder.Id).ExecuteUpdateAsync(x => x.SetProperty(o => o.DeliveryAgentId, agent.Id), Ct);
        }

        await MoveAsync(s, agentOrder.Id, "preparing", "in_the_way");
        (await ChangeAsync(s.Seller, agentOrder.Id, "delivered")).Status.Should().Be(HttpStatusCode.NotFound);
        var direct = (await PlaceAsync(s, "cash", (s.V1, 1)))[0];
        await MoveAsync(s, direct.Id, "preparing", "delivered");

        var (fail, failBody) = await ChangeAsync(s.Seller, direct.Id, "client_cancel", new JsonObject { ["rejected_reason"] = "by client" });
        (fail, failBody.ToJsonString()).Should().Be((HttpStatusCode.UnprocessableEntity, """{"status":"fail","data":null,"message":"The store cannot move the order to this status."}"""),
            "decision 9; G-05 decision 2 (D15) fills the message, G-08 decision 1 answers 422");
    }

    [Fact]
    public async Task Rejecting_or_cancelling_restocks_and_refunds_only_what_was_captured()
    {
        var s = await ShopAsync();
        var paid = (await PlaceAsync(s, "wallet", (s.V1, 2)))[0];
        var before = await BalanceAsync(s.Buyer);
        var reason = await AddReasonAsync();

        var (ok, rejected) = await ChangeAsync(s.Seller, paid.Id, "provider_reject", new JsonObject { ["reject_reason_id"] = reason });
        (ok, rejected["message"]!.GetValue<string>(), rejected["data"]!["status"]!.GetValue<string>()).Should().Be((HttpStatusCode.OK, "order rejected", "provider_reject"));
        (await BalanceAsync(s.Buyer)).Should().Be(before + paid.Total);
        await using (var db = api.CreateContext())
        {
            var refund = await db.Refunds.SingleAsync(r => r.OrderId == paid.Id, Ct);
            (refund.Reason, refund.OperationKey).Should().Be(("provider_reject", $"provider_reject:{paid.Id}:{refund.PaymentAllocationId}"));
            (await db.Orders.Where(o => o.Id == paid.Id).Select(o => o.RejectReasonId).SingleAsync(Ct),
                    await db.ProviderListingVariants.Where(v => v.Id == s.V1).Select(v => v.Quantity).SingleAsync(Ct),
                    await db.ProductVariants.Where(v => v.Id == s.PV1).Select(v => v.Quantity).SingleAsync(Ct))
                .Should().Be(((long?)reason, 50, 9));
        }

        (await ChangeAsync(s.Seller, paid.Id, "provider_reject", new JsonObject { ["rejected_reason"] = "again" })).Status.Should().Be(HttpStatusCode.NotFound);
        Ids(await GetAsync(PO + "?status=canceled", s.Seller)).Should().Equal(paid.Id);

        // A paid card order on its way is cancelled with its captured allocation back; an unpaid card order refunds nothing.
        var card = (await PlaceAsync(s, "card", (s.V2, 1)))[0];
        (await api.PostAsync($"{O}/{card.Id}/is_payment", new JsonObject { ["transactionId"] = "po-" + s.N }, s.Token)).Status.Should().Be(HttpStatusCode.OK);
        await MoveAsync(s, card.Id, "preparing", "in_the_way");
        var (cancelled, body) = await ChangeAsync(s.Seller, card.Id, "provider_cancel", new JsonObject { ["rejected_reason"] = "out of stock" });
        (cancelled, body["message"]!.GetValue<string>(), body["data"]!["provider_reject_reason"]!.GetValue<string>())
            .Should().Be((HttpStatusCode.OK, "order canceled", "out of stock"), "decision 5: Laravel always failed");
        (await BalanceAsync(s.Buyer)).Should().Be(before + paid.Total + card.Total);
        var unpaid = (await PlaceAsync(s, "card", (s.V2, 1)))[0];
        await using (var db = api.CreateContext())
        {
            // An attempt never captured is not money to give back.
            var attempt = new Payment { Purpose = "order", OrderId = unpaid.Id, UserId = s.Buyer, Method = "card", Amount = unpaid.Total, Status = "initiated", IdempotencyKey = "po-try-" + s.N };
            attempt.Allocations.Add(new PaymentAllocation { OrderId = unpaid.Id, Amount = unpaid.Total });
            db.Payments.Add(attempt);
            await db.SaveChangesAsync(Ct);
        }

        await MoveAsync(s, unpaid.Id, "preparing");
        (await ChangeAsync(s.Seller, unpaid.Id, "provider_cancel", new JsonObject { ["rejected_reason"] = "closed" })).Status.Should().Be(HttpStatusCode.OK);
        (await BalanceAsync(s.Buyer)).Should().Be(before + paid.Total + card.Total);
        await using (var db = api.CreateContext())
        {
            (await db.Refunds.CountAsync(r => r.OrderId == unpaid.Id, Ct), await db.ProviderListingVariants.Where(v => v.Id == s.V2).Select(v => v.Quantity).SingleAsync(Ct))
                .Should().Be((0, 50));
        }
    }

    [Fact]
    public async Task Status_changes_are_validated_like_laravels_change_status_request()
    {
        var s = await ShopAsync();
        var order = (await PlaceAsync(s, "cash", (s.V2, 1)))[0];
        async Task<IEnumerable<string>> Errors(JsonObject body)
        {
            var (status, json) = await api.SendAsync(HttpMethod.Post, "/api/provider/change_status/" + order.Id, body, s.Seller);
            status.Should().Be(HttpStatusCode.UnprocessableEntity, json.ToJsonString());
            return json["errors"]!.AsObject().Select(e => e.Key);
        }

        (await Errors([])).Should().Equal("status");
        (await Errors(new JsonObject { ["status"] = "pending" })).Should().Equal("status");
        (await Errors(new JsonObject { ["status"] = "provider_reject" })).Should().Equal("rejected_reason", "reject_reason_id");
        (await Errors(new JsonObject { ["status"] = "provider_cancel", ["rejected_reason"] = "x" })).Should().Equal("rejected_reason");
        (await Errors(new JsonObject { ["status"] = "client_cancel", ["reject_reason_id"] = 999999 })).Should().Equal("reject_reason_id");
        (await api.SendAsync(HttpMethod.Post, "/api/provider/change_status/" + order.Id, new JsonObject { ["status"] = "preparing" }, null)).Status
            .Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task The_dashboard_lists_a_providers_orders_with_the_unfiltered_profit()
    {
        var s = await ShopAsync();
        var admin = await AdminAsync();
        var cash = (await PlaceAsync(s, "cash", (s.V1, 1)))[0];
        var card = (await PlaceAsync(s, "card", (s.V2, 1)))[0];
        await MoveAsync(s, cash.Id, "preparing");
        var D = "/api/dashboard/provider_orders/" + s.S1;

        var page = await GetAsync(D, admin);
        Ids(page).Should().Equal(card.Id, cash.Id);
        (page["meta"]!["total"]!.GetValue<long>(), page["profit"]!.GetValue<double>(), page["data"]![0]!["client"]!["id"]!.GetValue<long>())
            .Should().Be((2L, (double)(cash.AppPrice + card.AppPrice), s.Buyer));
        var preparing = await GetAsync(D + "?status=preparing", admin);
        Ids(preparing).Should().Equal(cash.Id);
        preparing["profit"]!.GetValue<double>().Should().Be(page["profit"]!.GetValue<double>());
        Ids(await GetAsync(D + "?pay_type=card&user_id=" + s.Buyer, admin)).Should().Equal(card.Id);
        Ids(await GetAsync(D + "?provider_id=" + s.S2, admin)).Should().BeEmpty();
        Ids(await GetAsync(D + "?from_date=2020-01-01&to_date=2020-01-02", admin)).Should().BeEmpty();
        (await GetAsync(D + "?page=2", admin))["meta"]!["current_page"]!.GetValue<long>().Should().Be(2);
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/provider_orders/999999", null, admin)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendAsync(HttpMethod.Get, D, null, s.Seller)).Status.Should().NotBe(HttpStatusCode.OK, "a provider token is not staff");
    }

    private async Task<long> AddReasonAsync()
    {
        await using var db = api.CreateContext();
        var reason = new RejectReason { Type = "provider" };
        db.RejectReasons.Add(reason);
        await db.SaveChangesAsync(Ct);
        return reason.Id;
    }

    /// <summary>G-05 decision 2 (D15): a valid status the store cannot set is <c>fail</c> with the reason; G-08 decision 1: answered 422.</summary>
    [Fact]
    [Trait("Category", "G05")]
    [Trait("Category", "G08")]
    public async Task G05_D15_a_status_the_store_cannot_set_is_refused_with_its_reason()
    {
        var s = await ShopAsync();
        var order = (await PlaceAsync(s, "cash", (s.V2, 1)))[0];
        var reason = new JsonObject { ["rejected_reason"] = "by client" };

        var (status, body) = await ChangeAsync(s.Seller, order.Id, "client_cancel", reason);
        (status, body.ToJsonString()).Should().Be((HttpStatusCode.UnprocessableEntity, """{"status":"fail","data":null,"message":"The store cannot move the order to this status."}"""),
            "G-08 decision 1: 422, the body unchanged");
        (status, body) = await ChangeAsync(s.Seller, order.Id, "client_cancel", new JsonObject { ["rejected_reason"] = "by client" }, "ar");
        (status, body["status"]!.GetValue<string>(), body["message"]!.GetValue<string>()).Should().Be((HttpStatusCode.UnprocessableEntity, "fail", "لا يمكن للمتجر تغيير الطلب إلى هذه الحالة"));
        await using var db = api.CreateContext();
        (await db.Orders.Where(o => o.Id == order.Id).Select(o => o.Status).SingleAsync(Ct)).Should().Be("pending", "nothing changes");
    }

    /// <summary>
    /// G-05 decision 3 (D16): <c>sorted=old_to_new</c> lists the store's orders oldest first (ties by id ascending), with the
    /// filters and paging; without it, and on the client's and the dashboard's lists, newest first as before.
    /// </summary>
    [Fact]
    [Trait("Category", "G05")]
    public async Task G05_D16_old_to_new_lists_the_stores_orders_oldest_first()
    {
        var s = await ShopAsync();
        var a = (await PlaceAsync(s, "cash", (s.V1, 1)))[0];
        var b = (await PlaceAsync(s, "card", (s.V2, 1)))[0];
        var oldest = (await PlaceAsync(s, "cash", (s.V2, 1)))[0];
        await api.SqlAsync($"UPDATE orders SET created_at = '2026-01-02 10:00:00' WHERE id IN ({a.Id}, {b.Id})");
        await api.SqlAsync($"UPDATE orders SET created_at = '2026-01-01 10:00:00' WHERE id = {oldest.Id}");

        Ids(await GetAsync(PO + "?sorted=old_to_new", s.Seller)).Should().Equal(oldest.Id, a.Id, b.Id);
        Ids(await GetAsync(PO, s.Seller)).Should().Equal(b.Id, a.Id, oldest.Id);
        Ids(await GetAsync(PO + "?sorted=new_to_old", s.Seller)).Should().Equal(b.Id, a.Id, oldest.Id);
        Ids(await GetAsync(PO + "?sorted=old_to_new&pay_type=cash", s.Seller)).Should().Equal(oldest.Id, a.Id);
        var past = await GetAsync(PO + "?sorted=old_to_new&page=2", s.Seller);
        (Ids(past).Count, past["meta"]!["total"]!.GetValue<long>()).Should().Be((0, 3L));
        past["links"]!["first"]!.GetValue<string>().Should().Contain("sorted=old_to_new", "page links keep the sort");

        Ids(await GetAsync(O + "?sorted=old_to_new", s.Token)).Should().Equal([b.Id, a.Id, oldest.Id], "the client's list ignores it");
        Ids(await GetAsync("/api/dashboard/provider_orders/" + s.S1 + "?sorted=old_to_new", await AdminAsync())).Should()
            .Equal([b.Id, a.Id, oldest.Id], "the dashboard's list ignores it");
    }
}
