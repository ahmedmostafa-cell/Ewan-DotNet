using System.Net;
using System.Text.Json.Nodes;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Countries;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Accounting;

/// <summary>F-05: cash handed in by couriers, and the requester's side of withdrawals.</summary>
[Trait("Category", "F05")]
[Collection(Infrastructure.SeededDatabaseGroup.Name)]
public sealed class CashCollectionTests(CountriesApiFixture api) : IClassFixture<CountriesApiFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Pending_lists_delivered_cash_orders_whose_cash_is_not_recorded()
    {
        var courier = await CourierAsync();
        var withCourier = await OrderAsync("cash", "delivered", courier, 120);
        var noCourier = await OrderAsync("cash", "finished", null, 80);
        var card = await OrderAsync("card", "delivered", courier, 50);
        var onTheWay = await OrderAsync("cash", "in_the_way", courier, 60);
        var token = await AccountantAsync();

        var all = await PendingIdsAsync(token, "");
        all.Should().Contain([withCourier, noCourier]).And.NotContain([card, onTheWay]);
        (await PendingIdsAsync(token, $"delivery_agent_id={courier}")).Should().Equal(withCourier);
        (await PendingIdsAsync(token, "delivery_agent_id=none")).Should().Contain(noCourier).And.NotContain(withCourier);

        var page = await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/cash_collections/pending?delivery_agent_id={courier}", token);
        (page.Body["totals"]!["count"]!.GetValue<long>(), page.Body["totals"]!["expected"]!.GetValue<double>()).Should().Be((1, 120));
        var row = page.Body["data"]![0]!;
        (row["total"]!.GetValue<double>(), row["delivery_agent"]!["id"]!.GetValue<long>()).Should().Be((120, courier));
        row["delivered_at"]!.GetValue<string>().Should().MatchRegex(@"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}$");
        row["client"]!["name"]!.GetValue<string>().Should().NotBeEmpty();
    }

    [Fact]
    public async Task The_accountant_records_each_orders_cash_once_with_a_note_for_a_difference()
    {
        var courier = await CourierAsync();
        var exact = await OrderAsync("cash", "delivered", courier, 120);
        var shortPaid = await OrderAsync("cash", "finished", null, 80);
        var card = await OrderAsync("card", "delivered", courier, 50);
        var onTheWay = await OrderAsync("cash", "in_the_way", courier, 60);
        var token = await AccountantAsync();

        var recorded = await RecordAsync(token, new JsonObject { ["order_id"] = exact, ["collected_amount"] = "120" });
        recorded.Status.Should().Be(HttpStatusCode.OK);
        recorded.Body["message"]!.GetValue<string>().Should().Be("Cash collection recorded");
        var data = recorded.Body["data"]!;
        (data["expected_amount"]!.GetValue<double>(), data["collected_amount"]!.GetValue<double>(), data["difference"]!.GetValue<double>()).Should().Be((120, 120, 0));
        await using (var db = api.CreateContext())
        {
            var accountant = await db.Users.Where(u => u.Email == "accountant@ewan.test").Select(u => new { u.Id, u.FullName }).FirstAsync(Ct);
            (data["delivery_agent"]!["id"]!.GetValue<long>(), data["recorded_by"]!["id"]!.GetValue<long>(), data["recorded_by"]!["name"]!.GetValue<string>())
                .Should().Be((courier, accountant.Id, accountant.FullName));
        }

        (await PendingIdsAsync(token, "")).Should().NotContain(exact);

        (await RecordAsync(token, new JsonObject { ["order_id"] = exact, ["collected_amount"] = "120" })).Body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("order_id");
        var noNote = await RecordAsync(token, new JsonObject { ["order_id"] = shortPaid, ["collected_amount"] = "75.5" });
        noNote.Body["errors"]!["note"]![0]!.GetValue<string>().Should().Be("Add a note: the amount differs from the order total");
        var withNote = await RecordAsync(token, new JsonObject { ["order_id"] = shortPaid, ["collected_amount"] = "75.5", ["note"] = "Client paid 75.5" });
        withNote.Status.Should().Be(HttpStatusCode.OK);
        (withNote.Body["data"]!["delivery_agent"], withNote.Body["data"]!["difference"]!.GetValue<double>()).Should().Be(((JsonNode?)null, -4.5));

        foreach (var (body, field) in new (JsonObject, string)[]
        {
            (new() { ["order_id"] = card, ["collected_amount"] = "50" }, "order_id"),
            (new() { ["order_id"] = onTheWay, ["collected_amount"] = "60" }, "order_id"),
            (new() { ["order_id"] = 99999999, ["collected_amount"] = "1" }, "order_id"),
            (new() { ["collected_amount"] = "1" }, "order_id"),
            (new() { ["order_id"] = onTheWay, ["collected_amount"] = "1.234" }, "collected_amount"),
        })
        {
            var refused = await RecordAsync(token, body);
            refused.Status.Should().Be(HttpStatusCode.UnprocessableEntity, body.ToJsonString());
            refused.Body["errors"]!.AsObject().Select(e => e.Key).Should().Contain(field, body.ToJsonString());
        }

        // Two submissions for one order at once: exactly one row.
        var twice = await OrderAsync("cash", "delivered", courier, 40);
        var both = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => RecordAsync(token, new JsonObject { ["order_id"] = twice, ["collected_amount"] = "40" })));
        both.Select(r => r.Status).Should().BeEquivalentTo([HttpStatusCode.OK, HttpStatusCode.UnprocessableEntity]);
        await using var check = api.CreateContext();
        (await check.CashCollections.CountAsync(c => c.OrderId == twice, Ct)).Should().Be(1);
    }

    [Fact]
    public async Task A_correction_replaces_the_live_row_and_the_list_totals_follow_the_live_rows()
    {
        var courier = await CourierAsync();
        var order = await OrderAsync("cash", "delivered", courier, 100);
        var other = await OrderAsync("cash", "delivered", null, 30);
        var token = await AccountantAsync();
        var first = (await RecordAsync(token, new JsonObject { ["order_id"] = order, ["collected_amount"] = "90", ["note"] = "short" })).Body["data"]!["id"]!.GetValue<long>();
        (await RecordAsync(token, new JsonObject { ["order_id"] = other, ["collected_amount"] = "30" })).Status.Should().Be(HttpStatusCode.OK);

        (await CorrectAsync(token, first, new JsonObject { ["collected_amount"] = "100" })).Body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("note");
        var corrected = await CorrectAsync(token, first, new JsonObject { ["collected_amount"] = "100", ["note"] = "found the rest" });
        corrected.Status.Should().Be(HttpStatusCode.OK);
        corrected.Body["message"]!.GetValue<string>().Should().Be("Cash collection corrected");
        (corrected.Body["data"]!["corrects_id"]!.GetValue<long>(), corrected.Body["data"]!["difference"]!.GetValue<double>()).Should().Be((first, 0));
        var again = await CorrectAsync(token, first, new JsonObject { ["collected_amount"] = "95", ["note"] = "x" });
        again.Body["errors"]!["collection"]![0]!.GetValue<string>().Should().Be("This collection was already corrected; correct the latest one");
        (await CorrectAsync(token, 99999999, new JsonObject { ["collected_amount"] = "1", ["note"] = "x" })).Status.Should().Be(HttpStatusCode.NotFound);
        (await PendingIdsAsync(token, "")).Should().NotContain(order, "the correction is the live row");

        var list = await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/cash_collections?delivery_agent_id={courier}", token);
        list.Body["data"]!.AsArray().Select(r => r!["corrects_id"]?.GetValue<long>()).Should().Equal(first);
        (list.Body["totals"]!["expected"]!.GetValue<double>(), list.Body["totals"]!["collected"]!.GetValue<double>(), list.Body["totals"]!["difference"]!.GetValue<double>())
            .Should().Be((100, 100, 0));
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/cash_collections?delivery_agent_id=none", token)).Body["data"]!.AsArray()
            .Select(r => r!["order_id"]!.GetValue<long>()).Should().Contain(other).And.NotContain(order);
        var today = DateTime.UtcNow.AddHours(3).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        (await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/cash_collections?delivery_agent_id={courier}&from={today}", token)).Body["data"]!.AsArray().Should().ContainSingle();
        (await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/cash_collections?delivery_agent_id={courier}&to=2001-01-01", token)).Body["data"]!.AsArray().Should().BeEmpty();
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/cash_collections?from=soon", token)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Staff_without_the_cash_keys_are_refused()
    {
        var noRole = await StaffWithoutRoleAsync();
        foreach (var (method, path) in new[]
        {
            (HttpMethod.Get, "/api/dashboard/cash_collections/pending"), (HttpMethod.Get, "/api/dashboard/cash_collections"),
            (HttpMethod.Post, "/api/dashboard/cash_collections"), (HttpMethod.Post, "/api/dashboard/cash_collections/1/correct"),
        })
        {
            (await api.SendJsonAsync(method, path, noRole, new JsonObject())).Status.Should().Be(HttpStatusCode.Forbidden, path);
        }
    }

    [Fact]
    public async Task A_requester_sees_its_own_withdrawals_and_is_told_of_each_decision()
    {
        var (providerId, provider) = await ProviderWithWalletAsync(500);
        var admin = await api.TokenForAsync(u => u.Email == "superadmin@ewan.test");
        var bank = new JsonObject { ["amount"] = "100", ["iban"] = "SA0380000000608010167519", ["bank_name"] = "Bank", ["account_number"] = "123456789" };

        (await api.SendJsonAsync(HttpMethod.Post, "/api/provider/withdrawals", provider, bank.DeepClone())).Status.Should().Be(HttpStatusCode.OK);
        long first;
        await using (var db = api.CreateContext())
        {
            first = await db.Withdrawals.Where(w => w.UserId == providerId).Select(w => w.Id).SingleAsync(Ct);
            var staff = await db.Users.Where(u => u.Email == "accountant@ewan.test").Select(u => u.Id).FirstAsync(Ct);
            (await db.Notifications.CountAsync(n => n.UserId == staff && n.Data.Contains("\"notify_type\":\"withdrawal\"") && n.Data.Contains("\"notify_id\":" + first), Ct))
                .Should().Be(1, "F228: a provider's request tells the staff");
        }

        (await api.SendJsonAsync(HttpMethod.Post, $"/api/dashboard/change_status/{first}", admin, new JsonObject { ["status"] = "rejected", ["rejected_reason"] = "Wrong IBAN" }))
            .Status.Should().Be(HttpStatusCode.OK);
        (await api.SendJsonAsync(HttpMethod.Post, "/api/provider/withdrawals", provider, bank.DeepClone())).Status.Should().Be(HttpStatusCode.OK);
        long second;
        await using (var db = api.CreateContext())
        {
            second = await db.Withdrawals.Where(w => w.UserId == providerId && w.Status == "pending").Select(w => w.Id).SingleAsync(Ct);
            await db.Wallets.Where(w => w.UserId == providerId).ExecuteUpdateAsync(s => s.SetProperty(w => w.Balance, 0m), Ct);
        }

        (await api.SendJsonAsync(HttpMethod.Post, $"/api/dashboard/change_status/{second}", admin, new JsonObject { ["status"] = "accepted" }))
            .Status.Should().Be(HttpStatusCode.UnprocessableEntity, "insufficient balance");
        await using (var db = api.CreateContext())
        {
            await db.Wallets.Where(w => w.UserId == providerId).ExecuteUpdateAsync(s => s.SetProperty(w => w.Balance, 500m), Ct);
        }

        (await api.SendJsonAsync(HttpMethod.Post, $"/api/dashboard/change_status/{second}", admin, new JsonObject { ["status"] = "accepted" })).Status.Should().Be(HttpStatusCode.OK);

        await using (var db = api.CreateContext())
        {
            var notices = await db.Notifications.Where(n => n.UserId == providerId && n.Type == @"App\Notifications\WithdrawalStatusNotification").OrderBy(n => n.Id)
                .Select(n => n.Data).ToListAsync(Ct);
            notices.Should().HaveCount(2, "one per decision; the failed acceptance told no one");
            notices[0].Should().Contain("\"notify_status\":\"rejected\"").And.Contain("Your withdrawal request rejected: Wrong IBAN");
            notices[1].Should().Contain("\"notify_status\":\"accepted\"").And.Contain("\"notify_id\":" + second);
        }

        var mine = await api.SendJsonAsync(HttpMethod.Get, "/api/provider/withdrawals", provider);
        mine.Status.Should().Be(HttpStatusCode.OK);
        var rows = mine.Body["data"]!.AsArray();
        rows.Select(r => (r!["id"]!.GetValue<long>(), r["status"]!.GetValue<string>(), r["status_trans"]!.GetValue<string>()))
            .Should().Equal((second, "accepted", "Accepted"), (first, "rejected", "Rejected"));
        rows[1]!["rejected_reason"]!.GetValue<string>().Should().Be("Wrong IBAN");
        (await api.SendJsonAsync(HttpMethod.Get, "/api/client/withdrawals", await api.TokenForAsync(u => u.AccountType == AccountTypes.Client))).Body["data"]!.AsArray()
            .Select(r => r!["id"]!.GetValue<long>()).Should().NotContain([first, second]);
        (await api.SendJsonAsync(HttpMethod.Get, "/api/provider/withdrawals")).Status.Should().Be(HttpStatusCode.Unauthorized);
    }

    private async Task<List<long>> PendingIdsAsync(string token, string query)
    {
        var ids = new List<long>();
        for (var page = 1; ; page++)
        {
            var body = (await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/cash_collections/pending?{query}&page={page}", token)).Body;
            ids.AddRange(body["data"]!.AsArray().Select(r => r!["id"]!.GetValue<long>()));
            if (page >= body["meta"]!["last_page"]!.GetValue<int>())
            {
                return ids;
            }
        }
    }

    private Task<(HttpStatusCode Status, JsonNode Body)> RecordAsync(string token, JsonObject body) =>
        api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/cash_collections", token, body);

    private Task<(HttpStatusCode Status, JsonNode Body)> CorrectAsync(string token, long id, JsonObject body) =>
        api.SendJsonAsync(HttpMethod.Post, $"/api/dashboard/cash_collections/{id}/correct", token, body);

    private Task<string> AccountantAsync() => api.TokenForAsync(u => u.Email == "accountant@ewan.test");

    private async Task<long> CourierAsync()
    {
        await using var db = api.CreateContext();
        var courier = new DeliveryAgent { Name = "Courier F05", PhoneCode = "966", Phone = "55" + Random.Shared.Next(10_000_000, 99_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture), IsActive = true };
        db.DeliveryAgents.Add(courier);
        await db.SaveChangesAsync(Ct);
        return courier.Id;
    }

    /// <summary>A copy of a seeded order with the given payment type, status, courier and total (delivered ones carry a delivery time).</summary>
    private async Task<long> OrderAsync(string payType, string status, long? courier, decimal total)
    {
        await using var db = api.CreateContext();
        var order = await db.Orders.AsNoTracking().OrderBy(o => o.Id).FirstAsync(Ct);
        order.Id = 0;
        order.PayType = payType;
        order.Status = status;
        order.DeliveryAgentId = courier;
        order.Total = total;
        order.DeliveredAt = status is "delivered" or "finished" ? DateTime.UtcNow.AddMinutes(-Random.Shared.Next(1, 600)) : null;
        order.ReceiptCode = "F05" + Guid.NewGuid().ToString("N")[..9];
        db.Orders.Add(order);
        await db.SaveChangesAsync(Ct);
        return order.Id;
    }

    private async Task<string> StaffWithoutRoleAsync()
    {
        await using var db = api.CreateContext();
        var phone = "58" + Random.Shared.Next(10_000_000, 99_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var staff = new User { AccountType = AccountTypes.Staff, FullName = "No role", PhoneCode = "966", Phone = phone, IsActive = true, Email = $"norole{phone}@ewan.test" };
        db.Users.Add(staff);
        await db.SaveChangesAsync(Ct);
        return await api.TokenForAsync(u => u.Id == staff.Id);
    }

    private async Task<(long Id, string Token)> ProviderWithWalletAsync(decimal balance)
    {
        await using var db = api.CreateContext();
        var phone = "56" + Random.Shared.Next(10_000_000, 99_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var user = new User { AccountType = AccountTypes.Provider, FullName = "Vendor F05", PhoneCode = "966", Phone = phone, IsActive = true, Provider = new Provider { StoreName = "Store F05" } };
        db.Users.Add(user);
        await db.SaveChangesAsync(Ct);
        db.Wallets.Add(new Wallet { UserId = user.Id, Balance = balance });
        await db.SaveChangesAsync(Ct);
        return (user.Id, await api.TokenForAsync(u => u.Id == user.Id));
    }
}
