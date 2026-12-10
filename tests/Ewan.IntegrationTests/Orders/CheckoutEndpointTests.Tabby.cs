using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Ewan.API;
using Ewan.Application.Features.Orders;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Infrastructure;
using Mediator;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ewan.IntegrationTests.Orders;

/// <summary>F-06: Tabby — offered only with its key, one session per payment, captured once after Tabby confirms, refunds back to Tabby.</summary>
public sealed partial class CheckoutEndpointTests
{
    [Fact]
    [Trait("Category", "F06")]
    public async Task Tabby_is_offered_only_with_its_key_and_a_checkout_is_paid_by_one_captured_session()
    {
        var s = await ShopAsync();
        var fake = new FakeTabby();
        var tabby = api.Factory.WithTabby(fake);
        await api.SqlAsync($"UPDATE provider_listing_variants SET quantity = 50 WHERE id IN ({s.V1}, {s.V3})");
        await WithSettingsAsync(async () =>
        {
            // Off (no key): the pay type is unknown and the routes refuse.
            await CartAsync(s.Buyer, (s.V1, 1));
            (await RefusedAsync(s, Pay(s.Home, "tabby"))).Body["errors"]!["pay_type"].Should().NotBeNull("decision 1: no key, no Tabby");
            var cash = (await PlaceAsync(s, Pay(s.Home)))["id"]!.GetValue<long>();
            var off = await api.Factory.PostAsync($"{O}/{cash}/tabby", new JsonObject(), s.Token);
            (off.Status, off.Body["message"]!.GetValue<string>()).Should().Be((HttpStatusCode.UnprocessableEntity, "This payment method is not available"));
            (await api.Factory.PostAsync($"{O}/{cash}/tabby/confirm", new JsonObject { ["payment_id"] = "tp_x" }, s.Token)).Status.Should().Be(HttpStatusCode.NotFound);

            // On: a two-store checkout gives two unpaid Tabby orders.
            await CartAsync(s.Buyer, (s.V1, 1), (s.V3, 1));
            var (status, placed) = await tabby.PostAsync(O, Pay(s.Home, "tabby"), s.Token);
            status.Should().Be(HttpStatusCode.OK, placed.ToJsonString());
            List<Order> orders;
            string code;
            await using (var db = api.CreateContext())
            {
                var rep = await db.Orders.SingleAsync(o => o.Id == placed["data"]!["id"]!.GetValue<long>(), Ct);
                orders = await db.Orders.Where(o => o.CheckoutId == rep.CheckoutId).OrderBy(o => o.Id).ToListAsync(Ct);
                code = await db.Checkouts.Where(c => c.Id == rep.CheckoutId).Select(c => c.Code).SingleAsync(Ct);
            }

            orders.Select(o => (o.PayType, o.IsPayment)).Should().AllBeEquivalentTo(("tabby", "not_paid"));
            var (first, representative) = (orders[0], orders[^1]);

            // Refusals before any session: another pay type; Tabby down; Tabby declines the buyer.
            (await tabby.PostAsync($"{O}/{cash}/tabby", new JsonObject(), s.Token)).Body["message"]!.GetValue<string>().Should().Be("confirm the payment");
            fake.Sessions = FakeTabby.Mode.Down;
            (await tabby.PostAsync($"{O}/{representative.Id}/tabby", new JsonObject(), s.Token)).Body["message"]!.GetValue<string>()
                .Should().Be("The data was not saved, please try again");
            fake.Sessions = FakeTabby.Mode.Rejected;
            (await tabby.PostAsync($"{O}/{representative.Id}/tabby", new JsonObject(), s.Token)).Body["message"]!.GetValue<string>()
                .Should().Be("Tabby could not approve this purchase, please choose another payment method");
            fake.Sessions = FakeTabby.Mode.Ok;

            // Another order of the checkout pays itself only; the representative pays the checkout (Q-04 scope rule).
            var own = await tabby.PostAsync($"{O}/{first.Id}/tabby", new JsonObject(), s.Token);
            own.Status.Should().Be(HttpStatusCode.OK, own.Body.ToJsonString());
            var whole = await tabby.PostAsync($"{O}/{representative.Id}/tabby", new JsonObject(), s.Token);
            var paymentId = whole.Body["data"]!["payment_id"]!.GetValue<string>();
            whole.Body["data"]!["payment_url"]!.GetValue<string>().Should().Be("https://checkout.tabby.test/" + paymentId);
            var session = fake.Requests.Last(r => r.Path.EndsWith("/checkout", StringComparison.Ordinal)).Body!["payment"]!;
            (session["amount"]!.GetValue<string>(), session["order"]!["reference_id"]!.GetValue<string>(), session["order"]!["items"]!.AsArray().Count)
                .Should().Be((orders.Sum(o => o.Total).ToString("0.00", CultureInfo.InvariantCulture), code, 2));
            await using (var db = api.CreateContext())
            {
                var rows = await db.Payments.Where(p => p.Method == "tabby" && p.CheckoutId == representative.CheckoutId).OrderBy(p => p.Id).ToListAsync(Ct);
                rows.Select(p => (p.Purpose, p.OrderId, p.Amount, p.Status)).Should().Equal(
                    ("order", first.Id, first.Total, "initiated"), ("checkout", (long?)null, orders.Sum(o => o.Total), "initiated"));
            }

            // Not authorized yet: wait. A payment id of nobody: 404.
            Task<(HttpStatusCode Status, JsonNode Body)> Confirm(string id) =>
                tabby.PostAsync($"{O}/{representative.Id}/tabby/confirm", new JsonObject { ["payment_id"] = id }, s.Token);
            var early = await Confirm(paymentId);
            (early.Status, early.Body["message"]!.GetValue<string>()).Should().Be((HttpStatusCode.UnprocessableEntity, "The payment is not completed yet"));
            (await Confirm("tp_nobody")).Status.Should().Be(HttpStatusCode.NotFound);
            (await tabby.PostAsync($"{O}/{representative.Id}/tabby/confirm", new JsonObject(), s.Token)).Body["errors"]!["payment_id"].Should().NotBeNull();

            // Authorized for the amount: captured once, both orders paid, the order answered.
            fake.Set(paymentId, "AUTHORIZED");
            var paid = await Confirm(paymentId);
            (paid.Status, paid.Body["message"]!.GetValue<string>(), paid.Body["data"]!["id"]!.GetValue<long>()).Should().Be((HttpStatusCode.OK, "Paid successfully", representative.Id));
            var lookups = fake.Count("GET", "/payments/" + paymentId);
            (await Confirm(paymentId)).Status.Should().Be(HttpStatusCode.OK, "a captured payment answers again");
            (fake.Count("POST", paymentId + "/captures"), fake.Count("GET", "/payments/" + paymentId)).Should().Be((1, lookups), "without asking Tabby again");
            await using (var db = api.CreateContext())
            {
                var payment = await db.Payments.Include(p => p.Allocations).SingleAsync(p => p.GatewayReference == paymentId, Ct);
                (payment.Status, payment.CapturedAt is not null, payment.GatewayResponse!.Contains("buyer", StringComparison.Ordinal)).Should().Be(("captured", true, false));
                payment.Allocations.Select(a => (a.OrderId, a.Amount)).Should().Equal(orders.Select(o => (o.Id, o.Total)));
                (await db.Orders.Where(o => o.CheckoutId == representative.CheckoutId).Select(o => o.IsPayment).ToListAsync(Ct)).Should().AllBe("paid");
            }

            (await tabby.PostAsync($"{O}/{first.Id}/tabby", new JsonObject(), s.Token)).Body["message"]!.GetValue<string>().Should().Be("The order has been paid");
        }, Baseline());
    }

    [Fact]
    [Trait("Category", "F06")]
    public async Task A_Tabby_payment_is_captured_only_for_its_exact_amount_while_its_orders_are_payable_and_only_once()
    {
        var s = await ShopAsync();
        var fake = new FakeTabby();
        var tabby = api.Factory.WithTabby(fake);
        await api.SqlAsync($"UPDATE provider_listing_variants SET quantity = 50 WHERE id = {s.V1}");
        await WithSettingsAsync(async () =>
        {
            async Task<Order> OrderAsync()
            {
                await CartAsync(s.Buyer, (s.V1, 1));
                var id = (await tabby.PostAsync(O, Pay(s.Home, "tabby"), s.Token)).Body["data"]!["id"]!.GetValue<long>();
                await using var db = api.CreateContext();
                return await db.Orders.SingleAsync(o => o.Id == id, Ct);
            }

            async Task<string> SessionAsync(Order order) =>
                (await tabby.PostAsync($"{O}/{order.Id}/tabby", new JsonObject(), s.Token)).Body["data"]!["payment_id"]!.GetValue<string>();
            Task<(HttpStatusCode Status, JsonNode Body)> Confirm(Order order, string id) =>
                tabby.PostAsync($"{O}/{order.Id}/tabby/confirm", new JsonObject { ["payment_id"] = id }, s.Token);
            async Task<Payment> RowAsync(string id)
            {
                await using var db = api.CreateContext();
                return await db.Payments.SingleAsync(p => p.GatewayReference == id, Ct);
            }

            var order = await OrderAsync();

            // Rejected: failed, and it stays refused.
            var rejected = await SessionAsync(order);
            fake.Set(rejected, "REJECTED");
            (await Confirm(order, rejected)).Body["message"]!.GetValue<string>().Should().Be("The data was not saved, please try again");
            (await Confirm(order, rejected)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
            (await RowAsync(rejected)).Status.Should().Be("failed");
            var expired = await SessionAsync(order);
            fake.Set(expired, "EXPIRED");
            (await Confirm(order, expired)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
            (await RowAsync(expired)).Status.Should().Be("failed");

            // Tabby cannot be asked (it does not know the id): wait, nothing settled.
            var lost = await SessionAsync(order);
            fake.Payments.TryRemove(lost, out _);
            (await Confirm(order, lost)).Body["message"]!.GetValue<string>().Should().Be("The payment is not completed yet");
            (await RowAsync(lost)).Status.Should().Be("initiated");

            // Authorized for another amount, or another currency: closed, nothing captured, flagged.
            var more = await SessionAsync(order);
            fake.Set(more, "AUTHORIZED", order.Total + 1);
            var currency = await SessionAsync(order);
            fake.Set(currency, "AUTHORIZED", currency: "AED");
            foreach (var id in new[] { more, currency })
            {
                (await Confirm(order, id)).Status.Should().Be(HttpStatusCode.UnprocessableEntity, id);
                var row = await RowAsync(id);
                (row.Status, row.NeedsReview, fake.Count("POST", id + "/close"), fake.Count("POST", id + "/captures")).Should().Be(("cancelled", true, 1, 0), id);
            }

            // Tabby does not confirm the capture: not completed, still open; then the app and the webhook arrive together.
            var good = await SessionAsync(order);
            fake.Set(good, "AUTHORIZED");
            fake.Captures = FakeTabby.Mode.Down;
            (await Confirm(order, good)).Body["message"]!.GetValue<string>().Should().Be("The payment is not completed yet");
            (await RowAsync(good)).Status.Should().Be("initiated");
            fake.Captures = FakeTabby.Mode.Ok;
            var app = Confirm(order, good);
            var hook = WebhookAsync(tabby, $$"""{"id":"{{good}}","status":"authorized"}""", TabbyTestHost.WebhookSecret);
            await Task.WhenAll((Task)app, hook);
            ((await app).Status, (await hook).Status).Should().Be((HttpStatusCode.OK, HttpStatusCode.OK));
            (fake.Count("POST", good + "/captures") - 1).Should().Be(1, "one failed capture, then exactly one");
            (await RowAsync(good)).Status.Should().Be("captured");

            // An order cancelled after its session: the authorization is closed, no money taken; a session for it is refused.
            var gone = await OrderAsync();
            var late = await SessionAsync(gone);
            (await tabby.PostAsync($"{O}/cancel_order/{gone.Id}", new JsonObject { ["status"] = "client_cancel", ["rejected_reason"] = "changed my mind" }, s.Token))
                .Status.Should().Be(HttpStatusCode.OK);
            fake.Set(late, "AUTHORIZED");
            (await Confirm(gone, late)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
            ((await RowAsync(late)).Status, fake.Count("POST", late + "/close")).Should().Be(("cancelled", 1));
            (await tabby.PostAsync($"{O}/{gone.Id}/tabby", new JsonObject(), s.Token)).Body["message"]!.GetValue<string>().Should().Be("The data was not saved, please try again");

            // Already captured at Tabby (our answer was lost): recorded without capturing again.
            var closed = await OrderAsync();
            var done = await SessionAsync(closed);
            fake.Set(done, "CLOSED");
            (await Confirm(closed, done)).Status.Should().Be(HttpStatusCode.OK);
            ((await RowAsync(done)).Status, fake.Count("POST", done + "/captures")).Should().Be(("captured", 0));
        }, Baseline());
    }

    [Fact]
    [Trait("Category", "F06")]
    public async Task Tabby_webhooks_need_the_secret_and_apply_once_and_refunds_go_back_to_Tabby()
    {
        var s = await ShopAsync();
        var fake = new FakeTabby();
        var tabby = api.Factory.WithTabby(fake);
        await api.SqlAsync($"UPDATE provider_listing_variants SET quantity = 50 WHERE id = {s.V1}");
        await WithSettingsAsync(async () =>
        {
            // Webhook: secret header required; unreadable bodies and unknown payments are kept quiet; each delivery once.
            (await WebhookAsync(tabby, """{"id":"tp_a","status":"authorized"}""", null)).Status.Should().Be(HttpStatusCode.Unauthorized);
            (await WebhookAsync(tabby, """{"id":"tp_a","status":"authorized"}""", "wrong")).Status.Should().Be(HttpStatusCode.Unauthorized);
            (await WebhookAsync(api.Factory, """{"id":"tp_a","status":"authorized"}""", TabbyTestHost.WebhookSecret)).Status.Should().Be(HttpStatusCode.Unauthorized, "no secret configured");
            (await WebhookAsync(tabby, "not json", TabbyTestHost.WebhookSecret)).Status.Should().Be(HttpStatusCode.OK);
            var unknown = "tp_unknown_" + s.N.ToString(CultureInfo.InvariantCulture);
            for (var i = 0; i < 2; i++)
            {
                (await WebhookAsync(tabby, $$"""{"id":"{{unknown}}","status":"authorized"}""", TabbyTestHost.WebhookSecret)).Status.Should().Be(HttpStatusCode.OK);
            }

            await using (var db = api.CreateContext())
            {
                (await db.PaymentEvents.Where(e => e.EventId == unknown + ":AUTHORIZED").Select(e => e.PaymentId).ToListAsync(Ct)).Should().Equal((long?)null);
            }

            // Three paid Tabby orders (paid by webhook), then cancelled by the store: refunds are requested, the wallet untouched.
            var staffPhone = "5" + (s.N * 10 + 9).ToString("D8", CultureInfo.InvariantCulture);
            await using (var db = api.CreateContext())
            {
                db.Users.Add(new User { AccountType = AccountTypes.Staff, FullName = "Staff F06", PhoneCode = "966", Phone = staffPhone, IsActive = true });
                await db.SaveChangesAsync(Ct);
            }

            var paid = new List<(Order Order, string Payment)>();
            for (var i = 0; i < 3; i++)
            {
                await CartAsync(s.Buyer, (s.V1, 1));
                var id = (await tabby.PostAsync(O, Pay(s.Home, "tabby"), s.Token)).Body["data"]!["id"]!.GetValue<long>();
                var payment = (await tabby.PostAsync($"{O}/{id}/tabby", new JsonObject(), s.Token)).Body["data"]!["payment_id"]!.GetValue<string>();
                fake.Set(payment, "AUTHORIZED");
                var body = $$"""{"id":"{{payment}}","status":"authorized"}""";
                (await WebhookAsync(tabby, body, TabbyTestHost.WebhookSecret)).Status.Should().Be(HttpStatusCode.OK);
                (await WebhookAsync(tabby, body, TabbyTestHost.WebhookSecret)).Status.Should().Be(HttpStatusCode.OK, "the same delivery again");
                fake.Count("POST", payment + "/captures").Should().Be(1);
                await using var db = api.CreateContext();
                var order = await db.Orders.SingleAsync(o => o.Id == id, Ct);
                order.IsPayment.Should().Be("paid");
                (await db.PaymentEvents.CountAsync(e => e.EventId == payment + ":AUTHORIZED" && e.ProcessedAt != null, Ct)).Should().Be(1);
                paid.Add((order, payment));
            }

            decimal? before;
            await using (var db = api.CreateContext())
            {
                before = await db.Wallets.Where(w => w.UserId == s.Buyer).Select(w => (decimal?)w.Balance).FirstOrDefaultAsync(Ct);
            }

            foreach (var (order, _) in paid)
            {
                (await tabby.PostAsync($"{O}/cancel_order/{order.Id}", new JsonObject { ["status"] = "client_cancel", ["rejected_reason"] = "changed my mind" }, s.Token))
                    .Status.Should().Be(HttpStatusCode.OK);
            }

            await using (var db = api.CreateContext())
            {
                (await db.Wallets.Where(w => w.UserId == s.Buyer).Select(w => (decimal?)w.Balance).FirstOrDefaultAsync(Ct) ?? 0).Should().Be(before ?? 0, "decision 6: not to the wallet");
                var ids = paid.Select(p => p.Order.Id).ToList();
                (await db.Refunds.Where(r => ids.Contains(r.OrderId!.Value)).OrderBy(r => r.OrderId).Select(r => new { r.Status, r.Amount }).ToListAsync(Ct))
                    .Select(r => (r.Status, r.Amount)).Should().Equal(paid.Select(p => ("requested", p.Order.Total)));
            }

            // The worker's run: Tabby off sends nothing; on: refunded, refused for good (staff told), or retried later.
            (await SendRefundsAsync(api.Factory)).Should().Be(0);
            fake.Refunds[paid[1].Payment] = FakeTabby.Mode.Rejected;
            fake.Refunds[paid[2].Payment] = FakeTabby.Mode.Down;
            (await SendRefundsAsync(tabby)).Should().BeGreaterThanOrEqualTo(1);
            async Task<List<(string Status, string? Gateway)>> StatesAsync()
            {
                await using var db = api.CreateContext();
                var rows = new List<(string, string?)>();
                foreach (var (order, _) in paid)
                {
                    var refund = await db.Refunds.SingleAsync(r => r.OrderId == order.Id, Ct);
                    rows.Add((refund.Status, refund.GatewayRefundId));
                }

                return rows;
            }

            var states = await StatesAsync();
            states[0].Status.Should().Be("succeeded");
            states[0].Gateway.Should().StartWith("rf_");
            states.Skip(1).Select(x => x.Status).Should().Equal("failed", "requested");
            await using (var db = api.CreateContext())
            {
                var staff = await db.Users.Where(u => u.Phone == staffPhone).Select(u => u.Id).SingleAsync(Ct);
                (await db.Notifications.CountAsync(n => n.UserId == staff && n.Data.Contains("\"notify_type\":\"refund_failed\""), Ct)).Should().Be(1);
            }

            fake.Refunds[paid[2].Payment] = FakeTabby.Mode.Ok;
            await SendRefundsAsync(tabby);
            (await StatesAsync()).Select(x => x.Status).Should().Equal("succeeded", "failed", "succeeded");
            fake.Count("POST", paid[0].Payment + "/refunds").Should().Be(1, "a refund done is not sent again");
        }, Baseline());
    }

    private static async Task<int> SendRefundsAsync(WebApplicationFactory<ApiAssemblyMarker> factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IMediator>().Send(new SendInstallmentRefunds(), Ct);
    }

    private static async Task<(HttpStatusCode Status, JsonNode? Body)> WebhookAsync(WebApplicationFactory<ApiAssemblyMarker> factory, string body, string? secret)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/tabby");
        request.Headers.Host = "ewan.test";
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (secret is not null)
        {
            request.Headers.Add("X-Tabby-Secret", secret);
        }

        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await client.SendAsync(request, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        return (response.StatusCode, text.Length == 0 ? null : JsonNode.Parse(text));
    }
}
