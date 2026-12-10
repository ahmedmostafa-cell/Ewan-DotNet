using System.Net;
using System.Text.Json.Nodes;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Countries;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Delivery;

/// <summary>F-02: assign orders to delivery men, filter the dashboard orders by them, and the print sheet.</summary>
[Trait("Category", "F02")]
[Collection(Infrastructure.SeededDatabaseGroup.Name)]
public sealed class DeliveryAssignmentTests(CountriesApiFixture api) : IClassFixture<CountriesApiFixture>
{
    private const string Assign = "/api/dashboard/orders/assign_delivery_agent";
    private const string Unassign = "/api/dashboard/orders/unassign_delivery_agent";
    private static int _sequence;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Admin_assigns_a_batch_moves_it_and_unassigns_it()
    {
        var token = await Admin();
        var (first, second) = (await AgentAsync(token), await AgentAsync(token));
        var orders = new[] { await OrderAsync("preparing"), await OrderAsync("exit_from_the_store"), await OrderAsync("in_the_way") };

        var assigned = await api.SendJsonAsync(HttpMethod.Post, Assign, token, Body(first, orders));
        assigned.Status.Should().Be(HttpStatusCode.OK);
        assigned.Body["data"]!["count"]!.GetValue<int>().Should().Be(3);
        assigned.Body["message"]!.GetValue<string>().Should().Be("update successfully");
        await using (var db = api.CreateContext())
        {
            var rows = await db.Orders.AsNoTracking().Where(o => orders.Contains(o.Id)).ToListAsync(Ct);
            rows.Should().OnlyContain(o => o.DeliveryAgentId == first && o.AssignedAt != null);
        }

        (await api.SendJsonAsync(HttpMethod.Post, Assign, token, Body(second, orders[..1]))).Body["data"]!["count"]!.GetValue<int>().Should().Be(1, "re-assigning moves the order");
        var shown = (await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/orders/{orders[0]}", token)).Body["data"]!;
        shown["delivery_agent"]!["id"]!.GetValue<long>().Should().Be(second);
        shown["delivery_agent"]!.AsObject().Select(p => p.Key).Should().Equal("id", "name", "phone_code", "phone");
        shown["assigned_at"]!.GetValue<string>().Should().MatchRegex(@"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}$");
        shown["receipt_code"]!.GetValue<string>().Should().HaveLength(8);
        shown.AsObject().Select(p => p.Key).TakeLast(3).Should().Equal("delivery_agent", "assigned_at", "receipt_code");

        var cleared = await api.SendJsonAsync(HttpMethod.Post, Unassign, token, new JsonObject { ["order_ids"] = Ids(orders) });
        cleared.Body["data"]!["count"]!.GetValue<int>().Should().Be(3);
        var plain = (await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/orders/{orders[0]}", token)).Body["data"]!;
        plain["delivery_agent"].Should().BeNull();
        plain["assigned_at"].Should().BeNull();
    }

    [Fact]
    public async Task A_batch_with_one_bad_order_changes_nothing()
    {
        var token = await Admin();
        var agent = await AgentAsync(token);
        var good = await OrderAsync("preparing");
        foreach (var status in new[] { "pending", "delivered", "finished", "client_cancel", "provider_reject" })
        {
            var bad = await OrderAsync(status);
            var refused = await api.SendJsonAsync(HttpMethod.Post, Assign, token, Body(agent, [good, bad]));
            refused.Status.Should().Be(HttpStatusCode.UnprocessableEntity, status);
            refused.Body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("order_ids.1");
            refused.Body["errors"]!["order_ids.1"]![0]!.GetValue<string>().Should().Be("This order cannot be assigned to a delivery man in its current status");
        }

        (await Errors(Body(agent, [good, 99_999_999]))).Should().Equal("order_ids.1");
        (await Errors(Body(agent, [good, good]))).Should().BeEquivalentTo("order_ids.0", "order_ids.1");
        (await Errors(new JsonObject { ["delivery_agent_id"] = agent })).Should().Equal("order_ids");
        (await Errors(new JsonObject { ["delivery_agent_id"] = agent, ["order_ids"] = new JsonArray() })).Should().Equal("order_ids");
        (await Errors(new JsonObject { ["delivery_agent_id"] = agent, ["order_ids"] = Ids(Enumerable.Range(1, 101).Select(i => (long)i).ToArray()) })).Should().Contain("order_ids");
        (await Errors(new JsonObject { ["order_ids"] = Ids([good]) })).Should().Equal("delivery_agent_id");
        (await Errors(Body(99_999_999, [good]))).Should().Equal("delivery_agent_id");
        (await Errors(new JsonObject { ["delivery_agent_id"] = agent, ["order_ids"] = new JsonArray("abc") })).Should().Equal("order_ids.0");

        var idle = await AgentAsync(token, active: false);
        (await Errors(Body(idle, [good]))).Should().Equal(["delivery_agent_id"], "an inactive delivery man takes no orders");
        (await Errors(new JsonObject { ["order_ids"] = Ids([await OrderAsync("finished")]) }, Unassign)).Should().Equal(["order_ids.0"], "a delivered order keeps its courier");

        await using var db = api.CreateContext();
        (await db.Orders.AsNoTracking().FirstAsync(o => o.Id == good, Ct)).DeliveryAgentId.Should().BeNull("nothing changes when the batch is refused");

        async Task<IEnumerable<string>> Errors(JsonObject body, string path = Assign) =>
            (await api.SendJsonAsync(HttpMethod.Post, path, token, body)).Body["errors"]!.AsObject().Select(e => e.Key);
    }

    [Fact]
    public async Task The_orders_list_filters_by_delivery_man_or_none()
    {
        var token = await Admin();
        var agent = await AgentAsync(token);
        var (mine, other) = (await OrderAsync("preparing"), await OrderAsync("preparing"));
        await api.SendJsonAsync(HttpMethod.Post, Assign, token, Body(agent, [mine]));

        var his = (await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/orders?delivery_agent_id={agent}", token)).Body["data"]!.AsArray();
        his.Select(o => o!["id"]!.GetValue<long>()).Should().Equal(mine);
        var none = await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/orders?delivery_agent_id=none&status=preparing", token);
        none.Body["data"]!.AsArray().Should().OnlyContain(o => o!["delivery_agent"] == null);
        none.Body["data"]!.AsArray().Select(o => o!["id"]!.GetValue<long>()).Should().NotContain(mine);
        await using var db = api.CreateContext();
        var unassignedPreparing = await db.Orders.CountAsync(o => o.Status == "preparing" && o.DeliveryAgentId == null, Ct);
        none.Body["meta"]!["total"]!.GetValue<long>().Should().Be(unassignedPreparing);
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/orders?delivery_agent_id=", token)).Body["meta"]!["total"]!.GetValue<long>()
            .Should().BeGreaterThan(unassignedPreparing, "an empty value does not filter");
        other.Should().NotBe(mine);
    }

    [Fact]
    public async Task The_sheet_lists_his_open_orders_with_codes_and_the_cash_to_collect()
    {
        var token = await Admin();
        var agent = await AgentAsync(token);
        var cash = await OrderAsync("in_the_way", payType: "cash", isPayment: "not_paid");
        var card = await OrderAsync("preparing", payType: "card", isPayment: "paid");
        var paidCash = await OrderAsync("exit_from_the_store", payType: "cash", isPayment: "paid");
        var done = await OrderAsync("preparing");
        await api.SendJsonAsync(HttpMethod.Post, Assign, token, Body(agent, [cash, card, paidCash, done]));
        await using (var db = api.CreateContext())
        {
            await db.Orders.Where(o => o.Id == done).ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, "delivered"), Ct);
            await db.Orders.Where(o => o.Id == cash).ExecuteUpdateAsync(s => s.SetProperty(o => o.AssignedAt, DateTime.UtcNow.AddHours(-1)), Ct);
        }

        var sheet = await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/delivery_agents/{agent}/sheet", token);
        sheet.Status.Should().Be(HttpStatusCode.OK);
        var data = sheet.Body["data"]!;
        data["delivery_agent"]!["id"]!.GetValue<long>().Should().Be(agent);
        var orders = data["orders"]!.AsArray();
        orders.Select(o => o!["id"]!.GetValue<long>()).Should().Equal(cash, card, paidCash); // oldest assignment first; delivered left out
        await using (var db = api.CreateContext())
        {
            var cashOrder = await db.Orders.AsNoTracking().FirstAsync(o => o.Id == cash, Ct);
            orders[0]!["amount_to_collect"]!.GetValue<double>().Should().Be((double)cashOrder.Total);
            orders[0]!["receipt_code"]!.GetValue<string>().Should().Be(cashOrder.ReceiptCode);
            orders[0]!["qr_value"]!.GetValue<string>().Should().Be(cashOrder.ReceiptCode);
            data["amount_to_collect"]!.GetValue<double>().Should().Be((double)cashOrder.Total);
        }

        orders[1]!["amount_to_collect"]!.GetValue<double>().Should().Be(0, "a card order is paid");
        orders[2]!["amount_to_collect"]!.GetValue<double>().Should().Be(0, "a cash order already paid");
        data["orders_count"]!.GetValue<int>().Should().Be(3);
        orders[0]!.AsObject().Select(p => p.Key).Should().Equal("id", "status", "status_trans", "pay_type", "pay_type_trans", "is_payment", "client", "provider",
            "address", "items", "total_price", "amount_to_collect", "receipt_code", "qr_value", "assigned_at");
        orders[0]!["client"]!["name"]!.GetValue<string>().Should().NotBeEmpty();
        orders[0]!["items"]!.AsArray().Should().NotBeEmpty();
        data["printed_at"]!.GetValue<string>().Should().MatchRegex(@"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}$");

        var empty = (await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/delivery_agents/{await AgentAsync(token)}/sheet", token)).Body["data"]!;
        (empty["orders_count"]!.GetValue<int>(), empty["amount_to_collect"]!.GetValue<double>()).Should().Be((0, 0d));
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/delivery_agents/99999999/sheet", token)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/delivery_agents/x/sheet", token)).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Assigning_needs_its_own_permission_and_the_accountant_reads_the_sheet()
    {
        var accountant = await api.TokenForAsync(u => u.Email == "accountant@ewan.test");
        foreach (var path in new[] { Assign, Unassign })
        {
            (await api.SendJsonAsync(HttpMethod.Post, path)).Status.Should().Be(HttpStatusCode.Unauthorized);
            (await api.SendJsonAsync(HttpMethod.Post, path, accountant, new JsonObject())).Status.Should().Be(HttpStatusCode.Forbidden);
        }

        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/delivery_agents/1/sheet", accountant)).Status.Should().Be(HttpStatusCode.OK);
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/delivery_agents/1/sheet")).Status.Should().Be(HttpStatusCode.Unauthorized);
    }

    private Task<string> Admin() => api.TokenForAsync(u => u.Email == "superadmin@ewan.test");

    private async Task<long> AgentAsync(string token, bool active = true)
    {
        var n = Interlocked.Increment(ref _sequence);
        var body = new JsonObject { ["name"] = $"Sheet F02 {n}", ["phone_code"] = "966", ["phone"] = $"5799{n:D5}", ["is_active"] = active ? "1" : "0" };
        return (await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/delivery_agents", token, body)).Body["data"]!["id"]!.GetValue<long>();
    }

    /// <summary>A copy of a seeded order (same client, store, checkout and lines' prices) in the given state.</summary>
    private async Task<long> OrderAsync(string status, string? payType = null, string? isPayment = null)
    {
        await using var db = api.CreateContext();
        var template = await db.Orders.AsNoTracking().Include(o => o.Items).Where(o => o.Items.Count > 0 && o.AddressId != null).OrderBy(o => o.Id).FirstAsync(Ct);
        var n = Interlocked.Increment(ref _sequence);
        template.Id = 0;
        template.Status = status;
        template.PayType = payType ?? template.PayType;
        template.IsPayment = isPayment ?? template.IsPayment;
        template.DeliveryAgentId = null;
        template.AssignedAt = null;
        template.ReceiptCode = $"F02T{n:D4}";
        foreach (var item in template.Items)
        {
            item.Id = 0;
            item.OrderId = 0;
        }

        db.Orders.Add(template);
        await db.SaveChangesAsync(Ct);
        return template.Id;
    }

    private static JsonObject Body(long agent, long[] orders) => new() { ["delivery_agent_id"] = agent, ["order_ids"] = Ids(orders) };

    private static JsonArray Ids(long[] ids) => new(ids.Select(id => (JsonNode?)JsonValue.Create(id)).ToArray());
}
