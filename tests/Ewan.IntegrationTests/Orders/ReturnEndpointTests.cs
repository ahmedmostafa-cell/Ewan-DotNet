using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Ewan.Application.Identity;
using Ewan.Application.Orders;
using Ewan.Domain.Model;
using Ewan.Infrastructure.Seeding;
using Ewan.IntegrationTests.Auth;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Orders;

/// <summary>S-047: the client's return request, the provider's decisions (stock, refund, vendor ledger), the dashboard's returns.</summary>
[Trait("Category", "S047")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class ReturnEndpointTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string Password = "Secret12!";
    private const string O = "/api/client/orders";
    private const string R = "/api/client/return_orders";
    private const string PR = "/api/provider/return_orders";
    private const string CR = "/api/provider/change_return_status/";
    private const string DR = "/api/dashboard/return_orders";
    private static int _sequence = 980;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>S1 (token Seller) sells V1 (10, stock 50, product variant PV1) and V2 (20, stock 50); S2 (token Other) is another store.</summary>
    private sealed record Shop(long Buyer, string Token, long S1, long V1, long V2, long PV1, long Home, string Seller, string Other);

    private async Task<(long Id, string Token)> AccountAsync(string phone, bool store)
    {
        await using (var db = api.CreateContext())
        {
            var saudi = await db.Countries.FirstAsync(c => c.PhoneCode == "966", Ct);
            var user = new User
            {
                AccountType = AccountTypes.Provider,
                FullName = "Ret " + phone,
                Email = "rt" + phone + "@ewan.test",
                PhoneCode = "966",
                Phone = phone,
                Password = LaravelPasswordHasher.Hash(Password),
                IsActive = true,
                PhoneVerifiedAt = DateTime.UtcNow,
                CountryId = saudi.Id,
                Locale = "en",
                Provider = store ? new Provider { StoreName = "Ret " + phone, PhoneCode = "966", Phone = phone, RegisterCompleteStep = 2, Lat = 24.7m, Lng = 46.6m } : null,
            };
            db.Users.Add(user);
            await db.SaveChangesAsync(Ct);
            db.Wallets.Add(new Wallet { UserId = user.Id, Balance = 100 });
            await db.SaveChangesAsync(Ct);
        }

        var (_, body) = await api.PostAsync("/api/provider/login", new JsonObject
        {
            ["phone"] = phone,
            ["password"] = Password,
            ["country_id"] = 1,
            ["device_token"] = "rt-" + phone,
            ["type"] = "android",
        });
        await using var read = api.CreateContext();
        var id = await read.Users.Where(u => u.Phone == phone).Select(u => u.Id).SingleAsync(Ct);

        // Pushes go to devices; tests have no Firebase credentials.
        await read.Devices.Where(d => d.UserId == id).ExecuteDeleteAsync(Ct);
        return (id, (body["data"]?["token"] ?? body["token"])!.GetValue<string>());
    }

    private async Task<Shop> ShopAsync()
    {
        var n = Interlocked.Increment(ref _sequence);
        string Phone(int k) => "516" + (n * 10 + k).ToString("D6", CultureInfo.InvariantCulture);
        var (s1, seller) = await AccountAsync(Phone(1), true);
        var (_, other) = await AccountAsync(Phone(2), true);
        var (buyer, token) = await AccountAsync(Phone(3), false);
        await using var db = api.CreateContext();
        Product Make(string name)
        {
            var product = new Product { Code = "RT" + n + name, VerificationStatus = "verified", CreatedAt = DateTime.UtcNow };
            product.Translations.Add(new ProductTranslation { Locale = "en", Name = "Returned " + name, Slug = "rt-returned-" + name + n });
            product.Variants.Add(new ProductVariant { Quantity = 9, Price = 10, CreatedAt = DateTime.UtcNow });
            return product;
        }

        var (pa, pb) = (Make("a"), Make("b"));
        db.Products.AddRange(pa, pb);
        await db.SaveChangesAsync(Ct);
        ProviderListingVariant List(Product p, decimal price)
        {
            var listing = new ProviderListing
            {
                ProviderUserId = s1,
                ProductId = p.Id,
                Variants = { new ProviderListingVariant { ProductVariantId = p.Variants[0].Id, Quantity = 50, Price = price } },
            };
            db.ProviderListings.Add(listing);
            return listing.Variants[0];
        }

        var (v1, v2) = (List(pa, 10), List(pb, 20));
        var home = new Address { UserId = buyer, IsDefault = true, Lat = 24.8m, Lng = 46.7m, FullName = "Buyer", Name = "Home", PhoneCode = "966", Phone = Phone(3) };
        db.Addresses.Add(home);
        await db.SaveChangesAsync(Ct);
        return new Shop(buyer, token, s1, v1.Id, v2.Id, pa.Variants[0].Id, home.Id, seller, other);
    }

    /// <summary>Places one order of these lines through the API, delivered unless told otherwise; returns it with its item ids.</summary>
    private async Task<(Order Order, List<long> Items)> PlaceAsync(Shop s, string payType, bool deliver, params (long Variant, int Quantity)[] lines)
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
        var id = body["data"]!["id"]!.GetValue<long>();
        foreach (var next in deliver ? new[] { "preparing", "delivered" } : [])
        {
            var (code, changed) = await api.SendAsync(HttpMethod.Post, "/api/provider/change_status/" + id, new JsonObject { ["status"] = next }, s.Seller);
            code.Should().Be(HttpStatusCode.OK, changed.ToJsonString());
        }

        await using var read = api.CreateContext();
        return (await read.Orders.SingleAsync(o => o.Id == id, Ct), await read.OrderItems.Where(i => i.OrderId == id).OrderBy(i => i.Id).Select(i => i.Id).ToListAsync(Ct));
    }

    private static JsonObject Request(long order, params (long Item, object Quantity)[] lines) => new()
    {
        ["order_id"] = order,
        ["items"] = new JsonArray(lines.Select(l => (JsonNode)new JsonObject { ["id"] = l.Item, ["quantity"] = JsonValue.Create(l.Quantity) }).ToArray()),
    };

    private async Task<(HttpStatusCode Status, JsonNode Body)> DecideAsync(string token, long item, string status, string? reason = null)
    {
        var body = new JsonObject { ["status"] = status };
        if (reason is not null)
        {
            body["rejected_reason"] = reason;
        }

        return await api.SendAsync(HttpMethod.Post, CR + item, body, token);
    }

    private async Task<long> ReturnLineAsync(long orderItem)
    {
        await using var db = api.CreateContext();
        return await db.ReturnItems.Where(i => i.OrderItemId == orderItem).Select(i => i.Id).SingleAsync(Ct);
    }

    private async Task<decimal> BalanceAsync(long user)
    {
        await using var db = api.CreateContext();
        return await db.Wallets.Where(w => w.UserId == user).Select(w => w.Balance).SingleAsync(Ct);
    }

    private async Task<string> AdminAsync()
    {
        var (_, body) = await api.PostAsync("/api/dashboard/login", new JsonObject { ["email"] = "superadmin@ewan.test", ["password"] = SimulationSeeder.DemoPassword });
        return body["data"]!["token"]!.GetValue<string>();
    }

    /// <summary>Runs <paramref name="body"/> with <c>allowed_days_for_return</c> set, then restores it.</summary>
    private async Task WithAllowedDaysAsync(string? days, Func<Task> body)
    {
        string? before;
        await using (var db = api.CreateContext())
        {
            before = await db.Settings.Where(x => x.Key == "allowed_days_for_return").Select(x => x.Value).FirstOrDefaultAsync(Ct);
        }

        try
        {
            await api.SettingAsync("allowed_days_for_return", days);
            await body();
        }
        finally
        {
            await api.SettingAsync("allowed_days_for_return", before);
        }
    }

    [Fact]
    public async Task A_client_returns_lines_of_a_received_order_once()
    {
        var s = await ShopAsync();
        var (pending, pendingItems) = await PlaceAsync(s, "cash", false, (s.V1, 1));
        var (refused, body) = await api.PostAsync(R, Request(pending.Id, (pendingItems[0], 1)), s.Token);
        (refused, body.ToJsonString()).Should().Be((HttpStatusCode.UnprocessableEntity,
            """{"status":"fail","data":null,"message":"the order can be returned only after it is delivered"}"""), "decision 3");

        var (order, items) = await PlaceAsync(s, "cash", true, (s.V1, 2), (s.V2, 1));
        (await api.PostAsync(R, new JsonObject { ["order_id"] = order.Id }, s.Token)).Body.ToJsonString().Should().Contain("items", "decision 2: no 500 without items");
        var (_, twice) = await api.PostAsync(R, Request(order.Id, (items[0], 1), (items[0], 1)), s.Token);
        twice.ToJsonString().Should().Contain("items.1.id", "decision 2: a line listed twice is a duplicate");
        foreach (var (line, field) in new[] { ((999_999_999L, (object)1), "items.0.id"), ((items[0], -1), "items.0.quantity"), ((items[0], 3), "items.0.quantity") })
        {
            var (status, failed) = await api.PostAsync(R, Request(order.Id, line), s.Token);
            (status, failed.ToJsonString().Contains(field, StringComparison.Ordinal)).Should().Be((HttpStatusCode.UnprocessableEntity, true), field);
        }

        (await api.PostAsync(R, new JsonObject { ["order_id"] = new JsonArray(order.Id), ["items"] = new JsonArray("x") }, s.Token)).Status
            .Should().Be(HttpStatusCode.UnprocessableEntity, "array order id, scalar line");
        (await api.PostAsync(R, Request(order.Id, (items[0], 1)), s.Other)).Body["message"]!.GetValue<string>().Should().Be("you dont have permission to this order");

        var (created, data) = await api.PostFormAsync(R,
            [("order_id", order.Id.ToString(CultureInfo.InvariantCulture)), ("emoji", "4"), ("text", "too big"),
             ("items[0][id]", items[0].ToString(CultureInfo.InvariantCulture)), ("items[0][quantity]", "1"),
             ("items[1][id]", items[1].ToString(CultureInfo.InvariantCulture)), ("items[1][quantity]", "1")], "images[0]", s.Token);
        created.Should().Be(HttpStatusCode.OK, data.ToJsonString());
        var lines = data["data"]!["return_order_items"]!.AsArray();
        (data["message"]!.GetValue<string>(), data["data"]!["item_returned"]!.GetValue<bool>(), lines.Count, lines[0]!["returned_price"]!.GetValue<double>(),
                lines[1]!["returned_price"]!.GetValue<double>(), lines[0]!["status_trans"]!.GetValue<string>(), lines[0]!["reject_reason"]!.GetValue<string>(),
                lines[0]!["item"]!.AsObject().ContainsKey("is_rated"), data["data"]!["price_details"]!["total_price_after_returned"]!.GetValue<long>())
            .Should().Be(("تم الإرسال بنجاح", true, 2, 10d, 20d, "طلب جديد", "", true, 0L), "a multipart request without Accept-Language is Arabic");
        await using (var db = api.CreateContext())
        {
            var stored = await db.Returns.Include(r => r.Images).SingleAsync(r => r.OrderId == order.Id, Ct);
            (stored.Emoji, stored.Reason, stored.UserId, stored.Images.Count, stored.Status).Should().Be((4, "too big", s.Buyer, 1, "pending"));
            var notice = await db.Notifications.Where(x => x.UserId == s.S1).OrderByDescending(x => x.Id).Select(x => x.Data).FirstAsync(Ct);
            notice.Should().Contain("you have a new return order " + order.Id.ToString(CultureInfo.InvariantCulture));
        }

        (await api.PostAsync(R, Request(order.Id, (items[0], 1)), s.Token)).Body["message"]!.GetValue<string>().Should().Be("cant send return request twice");
        var image = (await api.SendAsync(HttpMethod.Get, PR, null, s.Seller)).Body["data"]![0]!["images"]!["1"]!;
        (image["url"]!.GetValue<string>().Contains("/images/return_orders/" + image["image"]!.GetValue<string>(), StringComparison.Ordinal)).Should().BeTrue();
        var (_, list) = await api.SendAsync(HttpMethod.Get, O, null, s.Token);
        list["data"]!.AsArray().Single(o => o!["id"]!.GetValue<long>() == order.Id)!["item_returned"]!.GetValue<long>().Should().Be(1);

        // allowed_days_for_return counts from the order's creation.
        var (late, lateItems) = await PlaceAsync(s, "cash", true, (s.V1, 1));
        await api.SqlAsync($"UPDATE orders SET created_at = UTC_TIMESTAMP() - INTERVAL 10 DAY WHERE id = {late.Id}");
        await WithAllowedDaysAsync("3", async () =>
            (await api.PostAsync(R, Request(late.Id, (lateItems[0], 1)), s.Token)).Body["message"]!.GetValue<string>().Should().Be("you skipped the allowed days for return"));
        await WithAllowedDaysAsync("30", async () =>
        {
            // A concurrent request that wins the unique order id (simulated by a failing insert) is the "twice" refusal.
            var trigger = "rt_race_" + late.Id.ToString(CultureInfo.InvariantCulture);
            await api.SqlAsync($"CREATE TRIGGER {trigger} BEFORE INSERT ON returns FOR EACH ROW BEGIN IF NEW.order_id = {late.Id} THEN " +
                "SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'race'; END IF; END");
            try
            {
                (await api.PostAsync(R, Request(late.Id, (lateItems[0], 1)), s.Token)).Body["message"]!.GetValue<string>().Should().Be("cant send return request twice");
            }
            finally
            {
                await api.SqlAsync($"DROP TRIGGER {trigger}");
            }

            (await api.PostAsync(R, Request(late.Id, (lateItems[0], 1)), s.Token)).Status.Should().Be(HttpStatusCode.OK);
        });
    }

    [Fact]
    [Trait("Category", "Q06")]
    public async Task Decisions_restock_refund_captured_money_and_reverse_the_vendor_sale()
    {
        var s = await ShopAsync();
        var (order, items) = await PlaceAsync(s, "wallet", true, (s.V1, 2), (s.V2, 1));
        (await api.PostAsync(R, Request(order.Id, (items[0], 1), (items[1], 1)), s.Token)).Status.Should().Be(HttpStatusCode.OK);
        var (a, b) = (await ReturnLineAsync(items[0]), await ReturnLineAsync(items[1]));

        var (_, listed) = await api.SendAsync(HttpMethod.Get, PR, null, s.Seller);
        var entry = listed["data"]!.AsArray().Single()!;
        (entry["order"]!["id"]!.GetValue<long>(), entry["user"]!["id"]!.GetValue<long>(), entry["emoji"]!.GetValue<string>(), entry["text"]!.GetValue<string>(),
                entry["total_returned_price"]!.GetValue<double>(), entry["images"]!.AsArray().Count, entry["order"]!["client"]!["id"]!.GetValue<long>())
            .Should().Be((order.Id, s.Buyer, "", "", 30d, 0, s.Buyer));
        (await api.SendAsync(HttpMethod.Get, PR, null, s.Other)).Body["data"]!.AsArray().Should().BeEmpty();
        (await api.SendAsync(HttpMethod.Get, PR + "/1", null, s.Seller)).Status.Should().Be(HttpStatusCode.InternalServerError, "decision 5");
        (await api.SendAsync(HttpMethod.Post, "/api/provider/delete_return_order/1", null, s.Seller)).Status.Should().Be(HttpStatusCode.InternalServerError);

        (await DecideAsync(s.Other, a, "accepted")).Status.Should().Be(HttpStatusCode.NotFound, "another store's line");
        (await DecideAsync(s.Seller, a, "rejected")).Status.Should().Be(HttpStatusCode.UnprocessableEntity, "a rejection needs its reason");
        var before = await BalanceAsync(s.Buyer);
        var (accepted, decided) = await DecideAsync(s.Seller, a, "accepted");
        (accepted, decided["message"]!.GetValue<string>(), decided["data"]!["status"]!.GetValue<string>(), decided["data"]!["item"]!.AsObject().ContainsKey("is_rated"))
            .Should().Be((HttpStatusCode.OK, "The return request has been accepted", "accepted", false));
        (await DecideAsync(s.Seller, a, "accepted")).Status.Should().Be(HttpStatusCode.NotFound, "a decided line");

        await using (var db = api.CreateContext())
        {
            (await db.ProviderListingVariants.Where(v => v.Id == s.V1).Select(v => v.Quantity).SingleAsync(Ct),
                    await db.ProductVariants.Where(v => v.Id == s.PV1).Select(v => v.Quantity).SingleAsync(Ct))
                .Should().Be((49, 8), "the returned unit is back on both stocks");
            var refund = await db.Refunds.SingleAsync(r => r.OrderId == order.Id, Ct);
            // Q-06 (Q04-N2): the line's 10 plus its 15% VAT; the store's sale is reversed at the line's price.
            (refund.Amount, refund.ReturnId is not null, refund.OperationKey.StartsWith("return_item:" + a.ToString(CultureInfo.InvariantCulture) + ":", StringComparison.Ordinal))
                .Should().Be((11.50m, true, true));
            var ledger = await db.VendorLedgerEntries.Where(e => e.OrderId == order.Id).OrderBy(e => e.Id).ToListAsync(Ct);
            ledger.Select(e => (e.Type, e.Amount)).Should().Equal(("sale", 40m), ("commission", -OrderMath.Commission(40, order.AppPercentage)), ("sale_reversal", -10m),
                ("commission_reversal", OrderMath.Commission(10, order.AppPercentage)));
            ledger[2].ReversesEntryId.Should().Be(ledger[0].Id);
        }

        (await BalanceAsync(s.Buyer) - before).Should().Be(11.50m);
        var (rejected, reply) = await DecideAsync(s.Seller, b, "rejected", "worn out");
        (rejected, reply["data"]!["reject_reason"]!.GetValue<string>(), reply["message"]!.GetValue<string>())
            .Should().Be((HttpStatusCode.OK, "worn out", "The return request has been rejected"), "Q-06 (DEC-S047-6): the reason is kept (Laravel never stored it)");
        await using (var db = api.CreateContext())
        {
            (await db.ProviderListingVariants.Where(v => v.Id == s.V2).Select(v => v.Quantity).SingleAsync(Ct),
                    await db.Returns.Where(r => r.OrderId == order.Id).Select(r => r.Status).SingleAsync(Ct))
                .Should().Be((49, "partially_accepted"));
            var notices = await db.Notifications.Where(x => x.UserId == s.Buyer && x.Type.Contains("ChangeReturnOrderStatusNotification")).OrderBy(x => x.Id)
                .Select(x => x.Data).ToListAsync(Ct);
            notices.Should().HaveCount(2);
            (notices[0].Contains("\"notify_status\":\"accepted\"", StringComparison.Ordinal), notices[1].Contains("\"notify_status\":\"rejected\"", StringComparison.Ordinal))
                .Should().Be((true, true));
        }

        var (_, shown) = await api.SendAsync(HttpMethod.Get, $"{O}/{order.Id}", null, s.Token);
        shown["data"]!["price_details"]!["total_price_after_returned"]!.GetValue<double>().Should().Be((double)(order.Total - 11.50m), "less the credit with its VAT (Q-06)");
    }

    [Fact]
    [Trait("Category", "G08")]
    public async Task G08_an_accepted_cash_return_credits_the_clients_wallet_once()
    {
        var s = await ShopAsync();
        var (order, items) = await PlaceAsync(s, "cash", true, (s.V1, 2), (s.V2, 1));
        (await api.PostAsync(R, Request(order.Id, (items[0], 1), (items[1], 1)), s.Token)).Status.Should().Be(HttpStatusCode.OK);
        var (a, b) = (await ReturnLineAsync(items[0]), await ReturnLineAsync(items[1]));

        var before = await BalanceAsync(s.Buyer);
        (await DecideAsync(s.Seller, a, "accepted")).Status.Should().Be(HttpStatusCode.OK);
        (await DecideAsync(s.Seller, a, "accepted")).Status.Should().Be(HttpStatusCode.NotFound, "a decided line is never credited twice");
        (await DecideAsync(s.Seller, b, "rejected", "worn out")).Status.Should().Be(HttpStatusCode.OK);

        // The 10 line plus its 15% VAT; the rejected line gives nothing back.
        (await BalanceAsync(s.Buyer) - before).Should().Be(11.50m);
        await using var db = api.CreateContext();
        var credit = await db.WalletTransactions.Where(t => t.OrderId == order.Id).SingleAsync(Ct);
        (credit.Type, credit.Amount, credit.UserId, credit.PaymentId, credit.BalanceAfter - credit.BalanceBefore)
            .Should().Be(("charge", 11.50m, s.Buyer, (long?)null, 11.50m), "a cash order has no payment to point at");
        (await db.Refunds.CountAsync(r => r.OrderId == order.Id, Ct)).Should().Be(0, "no captured payment was refunded");
        (await db.VendorLedgerEntries.Where(e => e.OrderId == order.Id && e.Type == "sale_reversal").Select(e => e.Amount).SingleAsync(Ct))
            .Should().Be(-10m, "the store's sale is reversed as for any other order");

        // A cash line the coupon paid for in full (no VAT) gives nothing back and writes no empty transaction.
        var (free, freeItems) = await PlaceAsync(s, "cash", true, (s.V1, 1));
        await api.SqlAsync($"UPDATE orders SET discount = items_total, vat_percentage = 0 WHERE id = {free.Id}");
        (await api.PostAsync(R, Request(free.Id, (freeItems[0], 1)), s.Token)).Status.Should().Be(HttpStatusCode.OK);
        var paid = await BalanceAsync(s.Buyer);
        (await DecideAsync(s.Seller, await ReturnLineAsync(freeItems[0]), "accepted")).Status.Should().Be(HttpStatusCode.OK);
        (await BalanceAsync(s.Buyer), await db.WalletTransactions.CountAsync(t => t.OrderId == free.Id, Ct)).Should().Be((paid, 0));
    }

    [Fact]
    [Trait("Category", "G09")]
    public async Task G09_wallet_lists_name_the_order_of_a_return_credit_and_null_otherwise()
    {
        var s = await ShopAsync();
        var (order, items) = await PlaceAsync(s, "cash", true, (s.V1, 1));
        (await api.PostAsync(R, Request(order.Id, (items[0], 1)), s.Token)).Status.Should().Be(HttpStatusCode.OK);
        (await DecideAsync(s.Seller, await ReturnLineAsync(items[0]), "accepted")).Status.Should().Be(HttpStatusCode.OK);
        long credit, plain;
        await using (var db = api.CreateContext())
        {
            var row = await db.WalletTransactions.Where(t => t.OrderId == order.Id).SingleAsync(Ct);
            var other = new WalletTransaction
            {
                UserId = s.Buyer,
                WalletId = row.WalletId,
                Type = "charge",
                Amount = 1,
                BalanceBefore = row.BalanceAfter,
                BalanceAfter = row.BalanceAfter,
                CreatedAt = row.CreatedAt,
                UpdatedAt = row.CreatedAt,
            };
            db.WalletTransactions.Add(other);
            await db.SaveChangesAsync(Ct);
            (credit, plain) = (row.Id, other.Id);
        }

        static JsonNode? OrderOf(JsonNode list, long id)
        {
            var movement = list.AsArray().Single(t => t!["id"]!.GetValue<long>() == id)!.AsObject();
            movement.ContainsKey("order").Should().BeTrue("every wallet list prints the order key");
            return movement["order"];
        }

        var admin = await AdminAsync();
        foreach (var (path, token, pick) in new (string, string, Func<JsonNode, JsonNode>)[]
        {
            ("/api/client/wallet_transations", s.Token, b => b["data"]!),
            ("/api/client/all_transations", s.Token, b => b["data"]!),
            ($"/api/dashboard/transactions/{s.Buyer}", admin, b => b["data"]!["transactions"]!),
        })
        {
            var (status, body) = await api.SendAsync(HttpMethod.Get, path, null, token);
            status.Should().Be(HttpStatusCode.OK, path);
            var list = pick(body);
            OrderOf(list, credit)!.ToJsonString().Should().Be($"{{\"id\":{order.Id}}}", path);
            OrderOf(list, plain).Should().BeNull(path);
        }
    }

    [Fact]
    [Trait("Category", "Q06")]
    public async Task Coupon_shares_and_captured_money_bound_the_credit_and_the_dashboard_lists_returns()
    {
        var s = await ShopAsync();
        var admin = await AdminAsync();
        // The coupon share each store's order carried (Q-04, E3: the credit is the line price less its share of it).
        async Task RedeemAsync(Order order, decimal discount) => await api.SqlAsync(
            string.Create(CultureInfo.InvariantCulture, $"UPDATE orders SET discount = {discount} WHERE id = {order.Id}"));

        await api.SqlAsync($"UPDATE wallets SET balance = 1000 WHERE user_id = {s.Buyer}");
        var (percent, percentItems) = await PlaceAsync(s, "wallet", true, (s.V1, 1));
        var (value, valueItems) = await PlaceAsync(s, "wallet", true, (s.V1, 1));
        var (big, bigItems) = await PlaceAsync(s, "wallet", true, (s.V2, 6));
        var (card, cardItems) = await PlaceAsync(s, "card", true, (s.V2, 1));
        var (unrecognized, unrecognizedItems) = await PlaceAsync(s, "cash", false, (s.V2, 1));
        await api.SqlAsync($"UPDATE orders SET status = 'delivered' WHERE id = {unrecognized.Id}");
        await RedeemAsync(percent, 1);
        await RedeemAsync(value, 5);
        await RedeemAsync(big, 5);
        await using (var db = api.CreateContext())
        {
            // The card order captured 3 only: its 20 credit stops there.
            db.Payments.Add(new Payment
            {
                Purpose = "order",
                OrderId = card.Id,
                UserId = s.Buyer,
                Method = "card",
                Amount = 3,
                Status = "captured",
                IdempotencyKey = $"rt-card-{card.Id}",
                Allocations = { new PaymentAllocation { OrderId = card.Id, Amount = 3 } },
            });
            await db.SaveChangesAsync(Ct);

            // Two more captured payments on the percent order: one already refunded in full, one untouched.
            foreach (var refunded in new[] { true, false })
            {
                var payment = new Payment
                {
                    Purpose = "order",
                    OrderId = percent.Id,
                    UserId = s.Buyer,
                    Method = "card",
                    Amount = 5,
                    Status = "captured",
                    IdempotencyKey = $"rt-{percent.Id}-{refunded}",
                    Allocations = { new PaymentAllocation { OrderId = percent.Id, Amount = 5 } },
                };
                db.Payments.Add(payment);
                await db.SaveChangesAsync(Ct);
                if (refunded)
                {
                    db.Refunds.Add(new Refund
                    {
                        PaymentId = payment.Id,
                        PaymentAllocationId = payment.Allocations[0].Id,
                        OrderId = percent.Id,
                        Amount = 5,
                        Status = "succeeded",
                        OperationKey = $"rt-refunded-{percent.Id}",
                    });
                    await db.SaveChangesAsync(Ct);
                }
            }
        }

        var paid = await BalanceAsync(s.Buyer);
        foreach (var (order, item) in new[] { (percent, percentItems[0]), (value, valueItems[0]), (big, bigItems[0]), (card, cardItems[0]), (unrecognized, unrecognizedItems[0]) })
        {
            (await api.PostAsync(R, Request(order.Id, (item, 1)), s.Token)).Status.Should().Be(HttpStatusCode.OK);
            (await DecideAsync(s.Seller, await ReturnLineAsync(item), "accepted")).Status.Should().Be(HttpStatusCode.OK);
        }

        // Q-04 (E3): 10 − 1 = 9 (from the first payment only), 10 − 5 = 5, 20 − 5 × 20/120 (0.83) = 19.17; the card order's 20
        // (no coupon) stops at its captured 3. Laravel's coupon percentages gave 1, 9.5 and nothing. Q-06 (Q04-N2): each adds
        // its line's 15% VAT (1.50, 1.50, 3), still within the captured money.
        // G-08 decision 3: the delivered cash order's 20 line plus its VAT (23) is credited too; Laravel credited nothing for cash.
        (await BalanceAsync(s.Buyer) - paid).Should().Be(10.50m + 6.50m + 22.17m + 3m + 23m);
        await using (var db = api.CreateContext())
        {
            (await db.ReturnItems.Where(i => i.OrderItemId == valueItems[0]).Select(i => i.AcceptedPrice).SingleAsync(Ct),
                    await db.ReturnItems.Where(i => i.OrderItemId == bigItems[0]).Select(i => i.AcceptedPrice).SingleAsync(Ct),
                    await db.Refunds.Where(r => r.OrderId == percent.Id && r.ReturnId != null).Select(r => r.Amount).SingleAsync(Ct),
                    await db.VendorLedgerEntries.CountAsync(e => e.OrderId == unrecognized.Id, Ct))
                .Should().Be((6.50m, 22.17m, 10.50m, 0), "Q-04 (E3) plus the line's VAT (Q-06, Q04-N2); a sale never recognized has nothing to reverse");
            (await db.Refunds.Where(r => r.OrderId == card.Id).SumAsync(r => r.Amount, Ct), await db.VendorLedgerEntries.CountAsync(e => e.OrderId == card.Id && e.Type == "sale_reversal", Ct),
                    await db.Returns.Where(r => r.OrderId == card.Id).Select(r => r.Status).SingleAsync(Ct))
                .Should().Be((3m, 1, "accepted"));
        }

        var mine = "?user_id=" + s.Buyer;
        var (_, page) = await api.SendAsync(HttpMethod.Get, DR + mine, null, admin);
        (page["meta"]!["total"]!.GetValue<long>(), page["data"]![0]!["order"]!["id"]!.GetValue<long>(), page["data"]![2]!["order"]!["id"]!.GetValue<long>())
            .Should().Be((5L, unrecognized.Id, big.Id));
        (await api.SendAsync(HttpMethod.Get, DR + mine + "&provider_id=" + s.S1 + "&from_date=2999-01-01", null, admin)).Body["meta"]!["total"]!.GetValue<long>()
            .Should().Be(5, "one date alone filters nothing");
        (await api.SendAsync(HttpMethod.Get, DR + mine + "&from_date=2020-01-01&to_date=2020-12-31", null, admin)).Body["data"]!.AsArray().Should().BeEmpty();
        (await api.SendAsync(HttpMethod.Get, DR + mine + "&page=2", null, admin)).Body["data"]!.AsArray().Should().BeEmpty();
        long returnId;
        await using (var db = api.CreateContext())
        {
            returnId = await db.Returns.Where(r => r.OrderId == value.Id).Select(r => r.Id).SingleAsync(Ct);
        }

        var (_, shown) = await api.SendAsync(HttpMethod.Get, $"{DR}/{returnId}", null, admin);
        (shown["data"]!["id"]!.GetValue<long>(), shown["data"]!["order"]!["price_details"]!["total_price_after_returned"]!.GetValue<double>(), shown["status"]!.GetValue<string>())
            .Should().Be((returnId, (double)(value.Total - 6.50m), "success"));
        await api.SqlAsync($"UPDATE users SET deleted_at = UTC_TIMESTAMP() WHERE id = {s.Buyer}");
        (await api.SendAsync(HttpMethod.Get, $"{DR}/{returnId}", null, admin)).Body["data"]!["user"].Should().BeNull("decision 7");
        await api.SqlAsync($"UPDATE users SET deleted_at = NULL WHERE id = {s.Buyer}");
        (await api.SendAsync(HttpMethod.Get, $"{DR}/abc", null, admin)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendAsync(HttpMethod.Get, $"{DR}/999999999", null, admin)).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    [Trait("Category", "Q04")]
    [Trait("Category", "Q06")]
    public async Task A_returned_line_gives_back_what_the_client_paid_for_it_after_the_coupon()
    {
        var s = await ShopAsync();
        await api.SqlAsync($"UPDATE wallets SET balance = 1000 WHERE user_id = {s.Buyer}");
        var code = "Q04R" + s.Buyer.ToString(CultureInfo.InvariantCulture);
        await using (var db = api.CreateContext())
        {
            db.Coupons.Add(new Coupon
            {
                Code = code,
                DiscountType = "percentage",
                DiscountAmount = 10,
                MaxDiscount = 50,
                MaxUsedNum = 5,
                StartAt = DateTime.UtcNow.AddDays(-1),
                EndAt = DateTime.UtcNow.AddDays(1),
            });
            await db.SaveChangesAsync(Ct);
        }

        // A wallet order of 2 × 10 + 1 × 20 = 40 with a 10% coupon (4 off), placed through the API and delivered.
        await using (var db = api.CreateContext())
        {
            db.Carts.Add(new Cart { UserId = s.Buyer, Items = { new CartItem { ProviderListingVariantId = s.V1, Quantity = 2 }, new CartItem { ProviderListingVariantId = s.V2, Quantity = 1 } } });
            await db.SaveChangesAsync(Ct);
        }

        var (status, placed) = await api.PostAsync(O, new JsonObject { ["address_id"] = s.Home, ["pay_type"] = "wallet", ["code"] = code }, s.Token);
        status.Should().Be(HttpStatusCode.OK, placed.ToJsonString());
        var orderId = placed["data"]!["id"]!.GetValue<long>();
        foreach (var next in new[] { "preparing", "delivered" })
        {
            (await api.SendAsync(HttpMethod.Post, "/api/provider/change_status/" + orderId, new JsonObject { ["status"] = next }, s.Seller)).Status.Should().Be(HttpStatusCode.OK);
        }

        Order order;
        List<long> items;
        await using (var db = api.CreateContext())
        {
            order = await db.Orders.SingleAsync(o => o.Id == orderId, Ct);
            items = await db.OrderItems.Where(i => i.OrderId == orderId).OrderBy(i => i.Id).Select(i => i.Id).ToListAsync(Ct);
        }

        (order.ItemsTotal, order.Discount).Should().Be((40m, 4m));
        var before = await BalanceAsync(s.Buyer);

        // The 20 line: 20 − 4 × 20/40 = 18 (Laravel: 10% of 20 = 2). Then one of the two 10s: 10 − 4 × 10/40 = 9 (Laravel: 1).
        // Q-06 (Q04-N2): plus each line's 15% VAT (3 and 1.50).
        (await api.PostAsync(R, Request(orderId, (items[1], 1), (items[0], 1)), s.Token)).Status.Should().Be(HttpStatusCode.OK);
        (await DecideAsync(s.Seller, await ReturnLineAsync(items[1]), "accepted")).Status.Should().Be(HttpStatusCode.OK);
        (await BalanceAsync(s.Buyer) - before).Should().Be(21m);
        (await DecideAsync(s.Seller, await ReturnLineAsync(items[0]), "accepted")).Status.Should().Be(HttpStatusCode.OK);
        (await BalanceAsync(s.Buyer) - before).Should().Be(31.50m, "the client paid 36 for the items and 6 VAT, and kept one 10 line (9 + 1.50 paid)");

        await using (var db = api.CreateContext())
        {
            (await db.ReturnItems.Where(i => items.Contains(i.OrderItemId)).OrderBy(i => i.OrderItemId).Select(i => i.AcceptedPrice).ToListAsync(Ct))
                .Should().Equal(10.50m, 21m);

            // The vendor's sale is still reversed at the line prices (coupons are Ewan-funded, R-01 §8.6).
            (await db.VendorLedgerEntries.Where(e => e.OrderId == orderId && e.Type == "sale_reversal").SumAsync(e => e.Amount, Ct)).Should().Be(-30m);
        }

        var (_, shown) = await api.SendAsync(HttpMethod.Get, $"{O}/{orderId}", null, s.Token);
        shown["data"]!["price_details"]!["total_price_after_returned"]!.GetValue<double>().Should().Be((double)(order.Total - 31.50m));

        // Without a coupon a line gives back its full price (S-047) and its 15% VAT (Q-06).
        var (plain, plainItems) = await PlaceAsync(s, "wallet", true, (s.V2, 1));
        var middle = await BalanceAsync(s.Buyer);
        (await api.PostAsync(R, Request(plain.Id, (plainItems[0], 1)), s.Token)).Status.Should().Be(HttpStatusCode.OK);
        (await DecideAsync(s.Seller, await ReturnLineAsync(plainItems[0]), "accepted")).Status.Should().Be(HttpStatusCode.OK);
        (await BalanceAsync(s.Buyer) - middle).Should().Be(23m);
    }
}
