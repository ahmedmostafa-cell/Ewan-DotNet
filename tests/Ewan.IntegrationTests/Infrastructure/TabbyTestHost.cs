using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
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
/// A stand-in for Tabby's payments API v2 (F-06): sessions, payments, captures, close and refunds held in memory. No
/// network is used.
/// </summary>
public sealed class FakeTabby : HttpMessageHandler
{
    private int _next;

    public enum Mode
    {
        Ok,
        Rejected,
        Down,
    }

    public sealed record Remote(string Status, decimal Amount, string Currency = "SAR");

    public ConcurrentDictionary<string, Remote> Payments { get; } = new(StringComparer.Ordinal);

    public ConcurrentQueue<(string Method, string Path, JsonNode? Body)> Requests { get; } = new();

    /// <summary>How the next sessions are answered (Rejected = Tabby declines the buyer).</summary>
    public Mode Sessions { get; set; } = Mode.Ok;

    /// <summary>Down = captures answer 500.</summary>
    public Mode Captures { get; set; } = Mode.Ok;

    /// <summary>How refunds of a payment are answered (Rejected = 400, Down = 500); unlisted = Ok.</summary>
    public ConcurrentDictionary<string, Mode> Refunds { get; } = new(StringComparer.Ordinal);

    public void Set(string id, string status, decimal? amount = null, string? currency = null) =>
        Payments.AddOrUpdate(id, _ => new Remote(status, amount ?? 0), (_, r) => r with { Status = status, Amount = amount ?? r.Amount, Currency = currency ?? r.Currency });

    public int Count(string method, string pathEnd) => Requests.Count(r => r.Method == method && r.Path.EndsWith(pathEnd, StringComparison.Ordinal));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath;
        var body = request.Content is null ? null : JsonNode.Parse(await request.Content.ReadAsStringAsync(cancellationToken));
        Requests.Enqueue((request.Method.Method, path, body));
        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (path.EndsWith("/checkout", StringComparison.Ordinal))
        {
            if (Sessions == Mode.Down)
            {
                return Answer(HttpStatusCode.InternalServerError, """{"error":"down"}""");
            }

            var id = "tp_" + Interlocked.Increment(ref _next).ToString(CultureInfo.InvariantCulture) + "_" + Guid.NewGuid().ToString("N")[..8];
            var amount = decimal.Parse(body!["payment"]!["amount"]!.GetValue<string>(), CultureInfo.InvariantCulture);
            Payments[id] = new Remote("CREATED", amount, body["payment"]!["currency"]!.GetValue<string>());
            var status = Sessions == Mode.Rejected ? "rejected" : "created";
            return Answer(HttpStatusCode.OK, "{\"id\":\"sess_" + id + "\",\"status\":\"" + status + "\",\"payment\":{\"id\":\"" + id
                + "\"},\"configuration\":{\"available_products\":{\"installments\":[{\"web_url\":\"https://checkout.tabby.test/" + id + "\"}]}}}");
        }

        var paymentId = parts[^1] is "captures" or "close" or "refunds" ? parts[^2] : parts[^1];
        if (!Payments.TryGetValue(paymentId, out var payment))
        {
            return Answer(HttpStatusCode.NotFound, """{"error":"not_found"}""");
        }

        switch (parts[^1])
        {
            case "captures":
                if (Captures == Mode.Down)
                {
                    return Answer(HttpStatusCode.InternalServerError, """{"error":"down"}""");
                }

                Set(paymentId, "CLOSED");
                break;
            case "close":
                Set(paymentId, "CLOSED");
                break;
            case "refunds":
                switch (Refunds.GetValueOrDefault(paymentId, Mode.Ok))
                {
                    case Mode.Rejected:
                        return Answer(HttpStatusCode.BadRequest, """{"error":"amount_exceeds"}""");
                    case Mode.Down:
                        return Answer(HttpStatusCode.ServiceUnavailable, """{"error":"down"}""");
                }

                var reference = body!["reference_id"]!.GetValue<string>();
                return Answer(HttpStatusCode.OK, Json(paymentId, Payments[paymentId], $$""","refunds":[{"id":"rf_{{reference}}","amount":"{{body["amount"]!.GetValue<string>()}}","reference_id":"{{reference}}"}]"""));
        }

        return Answer(HttpStatusCode.OK, Json(paymentId, Payments[paymentId], ""));
    }

    private static string Json(string id, Remote p, string extra) => string.Create(CultureInfo.InvariantCulture,
        $$"""{"id":"{{id}}","status":"{{p.Status.ToLowerInvariant()}}","amount":"{{p.Amount:0.00}}","currency":"{{p.Currency}}","buyer":{"name":"F06","phone":"+966500000000"}{{extra}}}""");

    private static HttpResponseMessage Answer(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}

/// <summary>The fixture's API with Tabby switched on (test-only keys, refund worker off) against a <see cref="FakeTabby"/>.</summary>
public static class TabbyTestHost
{
    public const string WebhookSecret = "f06-webhook-test-secret";

    public static WebApplicationFactory<ApiAssemblyMarker> WithTabby(this WebApplicationFactory<ApiAssemblyMarker> factory, FakeTabby tabby)
    {
        ArgumentNullException.ThrowIfNull(factory);
        return factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Tabby:SecretKey", "f06-integration-test-key");
            builder.UseSetting("Tabby:WebhookSecret", WebhookSecret);
            builder.UseSetting("Payments:RefundIntervalSeconds", "0");
            builder.ConfigureTestServices(services => services.AddHttpClient(TabbyOptions.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => tabby));
        });
    }
}
