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

/// <summary>F-07: Tamara — the instalment flow of F-06 with Tamara's authorise-then-capture, signed notifications and simplified refunds.</summary>
public sealed partial class CheckoutEndpointTests
{
    [Fact]
    [Trait("Category", "F07")]
    public async Task Tamara_is_offered_only_with_its_key_and_an_approved_order_is_authorised_then_captured_once()
    {
        var s = await ShopAsync();
        var fake = new FakeTamara();
        var tamara = api.Factory.WithTamara(fake);
        await api.SqlAsync($"UPDATE provider_listing_variants SET quantity = 50 WHERE id = {s.V1}");
        await WithSettingsAsync(async () =>
        {
            // Off (no token): the pay type is unknown and the routes refuse.
            await CartAsync(s.Buyer, (s.V1, 1));
            (await RefusedAsync(s, Pay(s.Home, "tamara"))).Body["errors"]!["pay_type"].Should().NotBeNull("decision 1: no token, no Tamara");
            var cash = (await PlaceAsync(s, Pay(s.Home)))["id"]!.GetValue<long>();
            (await api.Factory.PostAsync($"{O}/{cash}/tamara", new JsonObject(), s.Token)).Body["message"]!.GetValue<string>().Should().Be("This payment method is not available");

            async Task<Order> OrderAsync()
            {
                await CartAsync(s.Buyer, (s.V1, 1));
                var (status, placed) = await tamara.PostAsync(O, Pay(s.Home, "tamara"), s.Token);
                status.Should().Be(HttpStatusCode.OK, placed.ToJsonString());
                await using var db = api.CreateContext();
                return await db.Orders.SingleAsync(o => o.Id == placed["data"]!["id"]!.GetValue<long>(), Ct);
            }

            Task<(HttpStatusCode Status, JsonNode Body)> Start(Order order) => tamara.PostAsync($"{O}/{order.Id}/tamara", new JsonObject(), s.Token);
            async Task<string> SessionAsync(Order order) => (await Start(order)).Body["data"]!["payment_id"]!.GetValue<string>();
            Task<(HttpStatusCode Status, JsonNode Body)> Confirm(Order order, string id) =>
                tamara.PostAsync($"{O}/{order.Id}/tamara/confirm", new JsonObject { ["payment_id"] = id }, s.Token);
            async Task<Payment> RowAsync(string id)
            {
                await using var db = api.CreateContext();
                return await db.Payments.SingleAsync(p => p.GatewayProvider == "tamara" && p.GatewayReference == id, Ct);
            }

            var order = await OrderAsync();
            order.PayType.Should().Be("tamara");

            // Tamara declines the basket (4xx) or is down: refused, nothing recorded.
            fake.Sessions = FakeTamara.Mode.Rejected;
            (await Start(order)).Body["message"]!.GetValue<string>().Should().Be("Tamara could not approve this purchase, please choose another payment method");
            fake.Sessions = FakeTamara.Mode.Down;
            (await Start(order)).Body["message"]!.GetValue<string>().Should().Be("The data was not saved, please try again");
            fake.Sessions = FakeTamara.Mode.Ok;

            var started = await Start(order);
            var paymentId = started.Body["data"]!["payment_id"]!.GetValue<string>();
            started.Body["data"]!["payment_url"]!.GetValue<string>().Should().Be("https://checkout.tamara.test/" + paymentId);
            var sent = fake.Requests.Last(r => r.Path == "/checkout").Body!;
            (sent["total_amount"]!["amount"]!.GetValue<string>(), sent["payment_type"]!.GetValue<string>(), sent["instalments"]!.GetValue<int>(), sent["country_code"]!.GetValue<string>())
                .Should().Be((order.Total.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), "PAY_BY_INSTALMENTS", 3, "SA"));
            sent["consumer"]!["phone_number"]!.GetValue<string>().Should().StartWith("+966");

            // New: wait. Approved: authorised by us, then captured — once.
            (await Confirm(order, paymentId)).Body["message"]!.GetValue<string>().Should().Be("The payment is not completed yet");
            fake.Set(paymentId, "approved");
            var paid = await Confirm(order, paymentId);
            (paid.Status, paid.Body["message"]!.GetValue<string>()).Should().Be((HttpStatusCode.OK, "Paid successfully"));
            (fake.Count("POST", paymentId + "/authorise"), fake.Captures(paymentId)).Should().Be((1, 1));
            (await Confirm(order, paymentId)).Status.Should().Be(HttpStatusCode.OK);
            fake.Captures(paymentId).Should().Be(1, "a captured payment is not captured again");
            await using (var db = api.CreateContext())
            {
                (await db.Orders.Where(o => o.Id == order.Id).Select(o => o.IsPayment).SingleAsync(Ct)).Should().Be("paid");
                var row = await RowAsync(paymentId);
                (row.Method, row.Status, row.GatewayResponse!.Contains("consumer", StringComparison.Ordinal)).Should().Be(("tamara", "captured", false));
            }

            // Declined: failed. Approved for another amount: cancelled at Tamara, nothing captured. Captured already: recorded.
            var declinedOrder = await OrderAsync();
            var declined = await SessionAsync(declinedOrder);
            fake.Set(declined, "declined");
            (await Confirm(declinedOrder, declined)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
            (await RowAsync(declined)).Status.Should().Be("failed");

            var other = await SessionAsync(declinedOrder);
            fake.Set(other, "approved", declinedOrder.Total + 5);
            (await Confirm(declinedOrder, other)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
            ((await RowAsync(other)).Status, fake.Count("POST", other + "/cancel"), fake.Captures(other)).Should().Be(("cancelled", 1, 0));

            var done = await SessionAsync(declinedOrder);
            fake.Set(done, "fully_captured");
            (await Confirm(declinedOrder, done)).Status.Should().Be(HttpStatusCode.OK);
            ((await RowAsync(done)).Status, fake.Captures(done)).Should().Be(("captured", 0));
        }, Baseline());
    }

    [Fact]
    [Trait("Category", "F07")]
    public async Task Tamara_notifications_need_a_valid_signed_token_and_refunds_go_back_to_Tamara()
    {
        var s = await ShopAsync();
        var fake = new FakeTamara();
        var tamara = api.Factory.WithTamara(fake);
        await api.SqlAsync($"UPDATE provider_listing_variants SET quantity = 50 WHERE id = {s.V1}");
        await WithSettingsAsync(async () =>
        {
            var key = TamaraTestHost.NotificationKey;
            var valid = TamaraTestHost.Token(key, DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds());
            var body = """{"order_id":"tm-unknown","order_status":"approved","event_type":"order_approved"}""";

            // Missing, wrongly signed, expired, wrong algorithm, malformed: 401. Valid by query or by bearer: accepted.
            (await NotifyAsync(tamara, body, null, null)).Should().Be(HttpStatusCode.Unauthorized);
            (await NotifyAsync(tamara, body, TamaraTestHost.Token("another-key"), null)).Should().Be(HttpStatusCode.Unauthorized);
            (await NotifyAsync(tamara, body, TamaraTestHost.Token(key, DateTimeOffset.UtcNow.AddMinutes(-5).ToUnixTimeSeconds()), null)).Should().Be(HttpStatusCode.Unauthorized);
            (await NotifyAsync(tamara, body, TamaraTestHost.Token(key, alg: "none"), null)).Should().Be(HttpStatusCode.Unauthorized);
            (await NotifyAsync(tamara, body, "not.a-token.!!", null)).Should().Be(HttpStatusCode.Unauthorized);
            (await NotifyAsync(tamara, body, null, "Bearer " + TamaraTestHost.Token(key))).Should().Be(HttpStatusCode.OK, "no exp claim, signed");
            (await NotifyAsync(api.Factory, body, valid, null)).Should().Be(HttpStatusCode.Unauthorized, "no notification key configured");

            // Two orders paid through notifications (the second delivery of each changes nothing), then cancelled.
            var paid = new List<(long Order, string Payment, decimal Total)>();
            for (var i = 0; i < 2; i++)
            {
                await CartAsync(s.Buyer, (s.V1, 1));
                var id = (await tamara.PostAsync(O, Pay(s.Home, "tamara"), s.Token)).Body["data"]!["id"]!.GetValue<long>();
                var payment = (await tamara.PostAsync($"{O}/{id}/tamara", new JsonObject(), s.Token)).Body["data"]!["payment_id"]!.GetValue<string>();
                fake.Set(payment, "approved");
                var approved = $$"""{"order_id":"{{payment}}","order_status":"approved","event_type":"order_approved"}""";
                (await NotifyAsync(tamara, approved, valid, null)).Should().Be(HttpStatusCode.OK);
                (await NotifyAsync(tamara, approved, valid, null)).Should().Be(HttpStatusCode.OK);
                fake.Captures(payment).Should().Be(1);
                await using var db = api.CreateContext();
                var order = await db.Orders.SingleAsync(o => o.Id == id, Ct);
                order.IsPayment.Should().Be("paid");
                paid.Add((id, payment, order.Total));
                (await tamara.PostAsync($"{O}/cancel_order/{id}", new JsonObject { ["status"] = "client_cancel", ["rejected_reason"] = "changed my mind" }, s.Token))
                    .Status.Should().Be(HttpStatusCode.OK);
            }

            // Refunds are requested, then sent: Tamara refunds the first and refuses the second (failed, staff told).
            fake.Refunds[paid[1].Payment] = FakeTamara.Mode.Rejected;
            await using (var scope = tamara.Services.CreateAsyncScope())
            {
                await scope.ServiceProvider.GetRequiredService<IMediator>().Send(new SendInstallmentRefunds(), Ct);
            }

            await using (var db = api.CreateContext())
            {
                var rows = new List<(string, string?, decimal)>();
                foreach (var (order, _, _) in paid)
                {
                    var refund = await db.Refunds.SingleAsync(r => r.OrderId == order, Ct);
                    rows.Add((refund.Status, refund.GatewayRefundId, refund.Amount));
                }

                rows.Should().Equal(("succeeded", "rf-" + paid[0].Payment, paid[0].Total), ("failed", (string?)null, paid[1].Total));
                (await db.Notifications.CountAsync(n => n.Data.Contains("\"notify_type\":\"refund_failed\"") && n.Data.Contains("Tamara refused refund"), Ct))
                    .Should().BeGreaterThan(0);
            }

            var sent = fake.Requests.Single(r => r.Path.EndsWith("simplified-refund/" + paid[0].Payment, StringComparison.Ordinal)).Body!;
            sent["total_amount"]!["amount"]!.GetValue<string>().Should().Be(paid[0].Total.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
        }, Baseline());
    }

    private static async Task<HttpStatusCode> NotifyAsync(WebApplicationFactory<ApiAssemblyMarker> factory, string body, string? queryToken, string? authorization)
    {
        using var client = factory.CreateClient();
        var path = "/api/webhooks/tamara" + (queryToken is null ? "" : "?tamaraToken=" + Uri.EscapeDataString(queryToken));
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Host = "ewan.test";
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (authorization is not null)
        {
            request.Headers.TryAddWithoutValidation("Authorization", authorization);
        }

        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await client.SendAsync(request, Ct);
        return response.StatusCode;
    }
}
