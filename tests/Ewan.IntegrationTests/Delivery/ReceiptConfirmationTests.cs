using System.Net;
using System.Text.Json.Nodes;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Countries;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Delivery;

/// <summary>F-03: the client confirms receipt with the courier's code; staff override; the timeline shows every actor's steps.</summary>
[Trait("Category", "F03")]
[Collection(Infrastructure.SeededDatabaseGroup.Name)]
public sealed class ReceiptConfirmationTests(CountriesApiFixture api) : IClassFixture<CountriesApiFixture>
{
    private static int _sequence;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_client_confirms_with_the_code_and_the_order_is_delivered_once()
    {
        var (orderId, code, client, provider) = await OrderAsync("in_the_way", withAgent: true);
        var token = await api.TokenForAsync(u => u.Id == client);
        var path = $"/api/client/orders/{orderId}/confirm_receipt";

        var before = (await api.SendJsonAsync(HttpMethod.Get, $"/api/client/orders/{orderId}", token)).Body["data"]!;
        before["can_confirm_receipt"]!.GetValue<bool>().Should().BeTrue();
        before["delivery_agent"]!.AsObject().Select(p => p.Key).Should().Equal("name", "phone_code", "phone");
        before["receipt_confirmed_at"].Should().BeNull();
        before.AsObject().Select(p => p.Key).Should().NotContain("receipt_code", "the client never receives the code");

        var wrong = await api.SendJsonAsync(HttpMethod.Post, path, token, new JsonObject { ["code"] = "WRONG123" });
        wrong.Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        wrong.Body["errors"]!["code"]![0]!.GetValue<string>().Should().Be("The receipt code is not correct");
        (await api.SendJsonAsync(HttpMethod.Post, path, token, new JsonObject())).Body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("code");

        var confirmed = await api.SendJsonAsync(HttpMethod.Post, path, token, new JsonObject { ["code"] = "  " + code.ToLowerInvariant() + " " });
        confirmed.Status.Should().Be(HttpStatusCode.OK);
        confirmed.Body["message"]!.GetValue<string>().Should().Be("Receipt confirmed");
        var data = confirmed.Body["data"]!;
        data["status"]!.GetValue<string>().Should().Be("delivered");
        data["can_confirm_receipt"]!.GetValue<bool>().Should().BeFalse();
        data["receipt_confirmed_at"]!.GetValue<string>().Should().MatchRegex(@"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}$");
        data["order_status"]!.AsArray().Single(s => s!["key"]!.GetValue<string>() == "delivered")!["status"]!.GetValue<string>().Should().Be("in_progress");

        await using (var db = api.CreateContext())
        {
            var order = await db.Orders.AsNoTracking().FirstAsync(o => o.Id == orderId, Ct);
            (order.Status, order.IsPayment, order.DeliveredAt is not null, order.ReceiptConfirmedAt == order.DeliveredAt).Should().Be(("delivered", "paid", true, true));
            (await db.OrderStatusHistory.CountAsync(h => h.OrderId == orderId && h.Status == "delivered" && h.ChangedByUserId == client, Ct)).Should().Be(1);
            (await db.VendorLedgerEntries.Where(e => e.OrderId == orderId).Select(e => e.Type).ToListAsync(Ct)).Should().BeEquivalentTo("sale", "commission");
            (await db.Notifications.CountAsync(n => n.UserId == provider && n.Data.Contains("\"notify_id\":" + orderId), Ct)).Should().Be(1, "the store is told once");
        }

        var again = await api.SendJsonAsync(HttpMethod.Post, path, token, new JsonObject { ["code"] = "anything" });
        again.Status.Should().Be(HttpStatusCode.OK, "a repeated confirmation succeeds and changes nothing");
        await using (var db = api.CreateContext())
        {
            (await db.VendorLedgerEntries.CountAsync(e => e.OrderId == orderId, Ct)).Should().Be(2);
            (await db.Notifications.CountAsync(n => n.UserId == provider && n.Data.Contains("\"notify_id\":" + orderId), Ct)).Should().Be(1);
        }
    }

    [Fact]
    public async Task Only_the_ordering_client_confirms_an_order_the_courier_holds()
    {
        var (orderId, code, client, _) = await OrderAsync("in_the_way", withAgent: true);
        var stranger = await api.TokenForAsync(u => u.AccountType == AccountTypes.Client && u.Id != client);
        (await api.SendJsonAsync(HttpMethod.Post, $"/api/client/orders/{orderId}/confirm_receipt", stranger, new JsonObject { ["code"] = code }))
            .Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendJsonAsync(HttpMethod.Post, $"/api/client/orders/{orderId}/confirm_receipt", null, new JsonObject { ["code"] = code }))
            .Status.Should().Be(HttpStatusCode.Unauthorized);

        foreach (var (status, withAgent) in new[] { ("in_the_way", false), ("preparing", true), ("pending", true), ("client_cancel", true) })
        {
            var (other, otherCode, owner, _) = await OrderAsync(status, withAgent);
            var refused = await api.SendJsonAsync(HttpMethod.Post, $"/api/client/orders/{other}/confirm_receipt", await api.TokenForAsync(u => u.Id == owner),
                new JsonObject { ["code"] = otherCode });
            refused.Status.Should().Be(HttpStatusCode.UnprocessableEntity, $"{status}, agent {withAgent}");
            refused.Body["errors"]!["order"]![0]!.GetValue<string>().Should().Be("This order cannot be confirmed now");
        }

        var (held, heldCode, heldOwner, _) = await OrderAsync("exit_from_the_store", withAgent: true);
        (await api.SendJsonAsync(HttpMethod.Post, $"/api/client/orders/{held}/confirm_receipt", await api.TokenForAsync(u => u.Id == heldOwner),
            new JsonObject { ["code"] = heldCode })).Status.Should().Be(HttpStatusCode.OK, "the courier has it once it left the store");
    }

    [Fact]
    public async Task Staff_mark_an_order_with_a_courier_delivered_without_the_code()
    {
        var admin = await api.TokenForAsync(u => u.Email == "superadmin@ewan.test");
        var (orderId, _, client, _) = await OrderAsync("in_the_way", withAgent: true);
        var marked = await api.SendJsonAsync(HttpMethod.Post, $"/api/dashboard/orders/{orderId}/mark_delivered", admin);
        marked.Status.Should().Be(HttpStatusCode.OK);
        marked.Body["message"]!.GetValue<string>().Should().Be("The order was marked as delivered");
        await using (var db = api.CreateContext())
        {
            var order = await db.Orders.AsNoTracking().FirstAsync(o => o.Id == orderId, Ct);
            (order.Status, order.ReceiptConfirmedAt, order.DeliveredAt is not null).Should().Be(("delivered", (DateTime?)null, true));
            var staffId = await db.Users.Where(u => u.Email == "superadmin@ewan.test").Select(u => u.Id).FirstAsync(Ct);
            (await db.OrderStatusHistory.AnyAsync(h => h.OrderId == orderId && h.Status == "delivered" && h.ChangedByUserId == staffId, Ct)).Should().BeTrue();
        }

        var view = (await api.SendJsonAsync(HttpMethod.Get, $"/api/client/orders/{orderId}", await api.TokenForAsync(u => u.Id == client))).Body["data"]!;
        (view["can_confirm_receipt"]!.GetValue<bool>(), view["receipt_confirmed_at"]).Should().Be((false, (JsonNode?)null));

        (await api.SendJsonAsync(HttpMethod.Post, $"/api/dashboard/orders/{orderId}/mark_delivered", admin)).Status.Should().Be(HttpStatusCode.UnprocessableEntity, "already delivered");
        var (plain, _, _, _) = await OrderAsync("in_the_way", withAgent: false);
        (await api.SendJsonAsync(HttpMethod.Post, $"/api/dashboard/orders/{plain}/mark_delivered", admin)).Status.Should().Be(HttpStatusCode.UnprocessableEntity, "no courier: the store's flow");
        (await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/orders/99999999/mark_delivered", admin)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendJsonAsync(HttpMethod.Post, $"/api/dashboard/orders/{plain}/mark_delivered", await api.TokenForAsync(u => u.Email == "accountant@ewan.test")))
            .Status.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task The_timeline_marks_every_step_the_order_went_through_whoever_made_it()
    {
        var (orderId, _, client, provider) = await OrderAsync("in_the_way", withAgent: false);
        await using (var db = api.CreateContext())
        {
            db.OrderStatusHistory.AddRange(
                new OrderStatusHistory { OrderId = orderId, Status = "pending", ChangedByUserId = client },
                new OrderStatusHistory { OrderId = orderId, Status = "preparing", ChangedByUserId = provider });
            await db.SaveChangesAsync(Ct);
        }

        var steps = (await api.SendJsonAsync(HttpMethod.Get, $"/api/client/orders/{orderId}", await api.TokenForAsync(u => u.Id == client))).Body["data"]!["order_status"]!.AsArray()
            .ToDictionary(s => s!["key"]!.GetValue<string>(), s => s!["status"]!.GetValue<string>());
        (steps["pending"], steps["preparing"], steps["exit_from_the_store"], steps["in_the_way"], steps["delivered"])
            .Should().Be(("done", "done", "waiting", "in_progress", "waiting"), "the store's step counts; a skipped step stays waiting");
    }

    /// <summary>A copy of a seeded order (lines included) in the given state, with or without a courier; returns its id, code, client and store.</summary>
    private async Task<(long Id, string Code, long Client, long Provider)> OrderAsync(string status, bool withAgent)
    {
        await using var db = api.CreateContext();
        var template = await db.Orders.AsNoTracking().Include(o => o.Items).Where(o => o.Items.Count > 0 && o.AddressId != null).OrderBy(o => o.Id).FirstAsync(Ct);
        var agent = await db.DeliveryAgents.Where(a => a.IsActive).OrderBy(a => a.Id).Select(a => a.Id).FirstAsync(Ct);
        var n = Interlocked.Increment(ref _sequence);
        template.Id = 0;
        template.Status = status;
        template.IsPayment = "not_paid";
        template.DeliveryAgentId = withAgent ? agent : null;
        template.AssignedAt = withAgent ? DateTime.UtcNow : null;
        template.DeliveredAt = null;
        template.ReceiptConfirmedAt = null;
        template.ReceiptCode = $"F03R{n:D4}";
        foreach (var item in template.Items)
        {
            item.Id = 0;
            item.OrderId = 0;
        }

        db.Orders.Add(template);
        await db.SaveChangesAsync(Ct);
        return (template.Id, template.ReceiptCode, template.UserId, template.ProviderUserId);
    }
}
