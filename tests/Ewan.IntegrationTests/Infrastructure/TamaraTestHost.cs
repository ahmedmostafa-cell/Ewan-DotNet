using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Ewan.API;
using Ewan.Infrastructure.Payments;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Ewan.IntegrationTests.Infrastructure;

/// <summary>
/// A stand-in for Tamara's API (F-07): checkout, order lookup, authorise, capture (refused unless authorised — the real
/// rule), cancel and simplified refunds, held in memory. No network is used.
/// </summary>
public sealed class FakeTamara : HttpMessageHandler
{
    private int _next;

    public enum Mode
    {
        Ok,
        Rejected,
        Down,
    }

    public sealed record Remote(string Status, decimal Amount, string Currency = "SAR");

    public ConcurrentDictionary<string, Remote> Orders { get; } = new(StringComparer.Ordinal);

    public ConcurrentQueue<(string Method, string Path, JsonNode? Body)> Requests { get; } = new();

    public Mode Sessions { get; set; } = Mode.Ok;

    public ConcurrentDictionary<string, Mode> Refunds { get; } = new(StringComparer.Ordinal);

    public void Set(string id, string status, decimal? amount = null) =>
        Orders.AddOrUpdate(id, _ => new Remote(status, amount ?? 0), (_, r) => r with { Status = status, Amount = amount ?? r.Amount });

    public int Count(string method, string pathEnd) => Requests.Count(r => r.Method == method && r.Path.EndsWith(pathEnd, StringComparison.Ordinal));

    public int Captures(string id) => Requests.Count(r => r.Path.EndsWith("/payments/capture", StringComparison.Ordinal) && r.Body?["order_id"]?.GetValue<string>() == id);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath;
        var body = request.Content is null ? null : JsonNode.Parse(await request.Content.ReadAsStringAsync(cancellationToken));
        Requests.Enqueue((request.Method.Method, path, body));
        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (path == "/checkout")
        {
            switch (Sessions)
            {
                case Mode.Down:
                    return Answer(HttpStatusCode.BadGateway, """{"message":"down"}""");
                case Mode.Rejected:
                    return Answer(HttpStatusCode.BadRequest, """{"message":"Order amount is not eligible","errors":[{"error_code":"not_eligible"}]}""");
            }

            var id = "tm-" + Interlocked.Increment(ref _next).ToString(CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N")[..8];
            Orders[id] = new Remote("new", decimal.Parse(body!["total_amount"]!["amount"]!.GetValue<string>(), CultureInfo.InvariantCulture));
            return Answer(HttpStatusCode.OK, "{\"order_id\":\"" + id + "\",\"checkout_id\":\"ck-" + id + "\",\"checkout_url\":\"https://checkout.tamara.test/" + id + "\",\"status\":\"new\"}");
        }

        if (path == "/payments/capture")
        {
            var captured = body!["order_id"]!.GetValue<string>();
            if (!Orders.TryGetValue(captured, out var order) || order.Status != "authorised")
            {
                return Answer(HttpStatusCode.BadRequest, """{"message":"Order is not authorised"}""");
            }

            Set(captured, "fully_captured");
            return Answer(HttpStatusCode.OK, "{\"capture_id\":\"cp-" + captured + "\",\"order_id\":\"" + captured + "\",\"status\":\"fully_captured\"}");
        }

        var orderId = parts[^1] is "authorise" or "cancel" ? parts[^2] : parts[^1];
        if (!Orders.TryGetValue(orderId, out var remote))
        {
            return Answer(HttpStatusCode.NotFound, """{"message":"Order not found"}""");
        }

        switch (parts[^1])
        {
            case "authorise":
                if (remote.Status != "approved")
                {
                    return Answer(HttpStatusCode.BadRequest, """{"message":"Order is not approved"}""");
                }

                Set(orderId, "authorised");
                return Answer(HttpStatusCode.OK, "{\"order_id\":\"" + orderId + "\",\"status\":\"authorised\"}");
            case "cancel":
                Set(orderId, "canceled");
                return Answer(HttpStatusCode.OK, "{\"order_id\":\"" + orderId + "\",\"status\":\"canceled\"}");
        }

        if (parts.Contains("simplified-refund"))
        {
            switch (Refunds.GetValueOrDefault(orderId, Mode.Ok))
            {
                case Mode.Rejected:
                    return Answer(HttpStatusCode.BadRequest, """{"message":"Refund amount exceeds the captured amount"}""");
                case Mode.Down:
                    return Answer(HttpStatusCode.ServiceUnavailable, """{"message":"down"}""");
            }

            return Answer(HttpStatusCode.OK, "{\"order_id\":\"" + orderId + "\",\"refund_id\":\"rf-" + orderId + "\"}");
        }

        return Answer(HttpStatusCode.OK, string.Create(CultureInfo.InvariantCulture,
            $$$"""{"order_id":"{{{orderId}}}","status":"{{{remote.Status}}}","total_amount":{"amount":{{{remote.Amount}}},"currency":"{{{remote.Currency}}}"},"consumer":{"first_name":"F07"}}"""));
    }

    private static HttpResponseMessage Answer(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}

/// <summary>The fixture's API with Tamara switched on (test-only token and notification key, refund worker off) against a <see cref="FakeTamara"/>.</summary>
public static class TamaraTestHost
{
    public const string NotificationKey = "f07-notification-test-key";

    public static WebApplicationFactory<ApiAssemblyMarker> WithTamara(this WebApplicationFactory<ApiAssemblyMarker> factory, FakeTamara tamara)
    {
        ArgumentNullException.ThrowIfNull(factory);
        return factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Tamara:ApiToken", "f07-integration-test-token");
            builder.UseSetting("Tamara:NotificationKey", NotificationKey);
            builder.UseSetting("Payments:RefundIntervalSeconds", "0");
            builder.ConfigureTestServices(services => services.AddHttpClient(TamaraOptions.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => tamara));
        });
    }

    /// <summary>A notification token as Tamara signs it (HS256); <paramref name="expires"/> in Unix seconds, or none.</summary>
    public static string Token(string key, long? expires = null, string alg = "HS256")
    {
        static string B64(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var header = B64(Encoding.UTF8.GetBytes("{\"alg\":\"" + alg + "\",\"typ\":\"JWT\"}"));
        var claims = expires is { } exp ? "{\"iat\":1,\"exp\":" + exp.ToString(CultureInfo.InvariantCulture) + "}" : "{\"iat\":1}";
        var payload = B64(Encoding.UTF8.GetBytes(claims));
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(key));
        return header + "." + payload + "." + B64(hmac.ComputeHash(Encoding.ASCII.GetBytes(header + "." + payload)));
    }
}
