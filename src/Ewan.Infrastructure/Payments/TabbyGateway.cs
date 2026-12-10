using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ewan.Application.Payments;
using Microsoft.Extensions.Logging;

namespace Ewan.Infrastructure.Payments;

/// <summary>
/// Configuration section <c>Tabby</c> (environment <c>Tabby__SecretKey</c>, …). The keys are the owner's (BA-05) and are
/// never committed: an empty secret key means Tabby is not offered (F-06 decision 1).
/// </summary>
public sealed class TabbyOptions
{
    public const string Section = "Tabby";

    public const string HttpClientName = "tabby";

    public string SecretKey { get; set; } = "";

    public string MerchantCode { get; set; } = "";

    public Uri BaseUrl { get; set; } = new("https://api.tabby.ai/api/v2/");

    public string Currency { get; set; } = "SAR";

    public string WebhookHeader { get; set; } = "X-Tabby-Secret";

    public string WebhookSecret { get; set; } = "";

    /// <summary>The pages Tabby sends the buyer back to; the app's web view watches for them (FE-44).</summary>
    public Uri SuccessUrl { get; set; } = new("https://ewan.sa/payments/tabby/success");

    public Uri CancelUrl { get; set; } = new("https://ewan.sa/payments/tabby/cancel");

    public Uri FailureUrl { get; set; } = new("https://ewan.sa/payments/tabby/failure");

    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>How often the refund worker runs; zero switches it off (decision 7).</summary>
    public TimeSpan RefundInterval { get; set; } = TimeSpan.FromSeconds(60);
}

/// <summary>
/// Tabby's payments API v2 with the secret key as Bearer token. Every failure (timeout, error answer, unreadable body) is
/// logged and answered as "no answer", so no money is ever treated as taken on a guess.
/// </summary>
public sealed partial class TabbyGateway(IHttpClientFactory http, TabbyOptions options, ILogger<TabbyGateway> logger) : ITabbyGateway
{
    public bool Enabled => !string.IsNullOrWhiteSpace(options.SecretKey);

    public string Currency => options.Currency;

    public string WebhookHeader => options.WebhookHeader;

    public bool WebhookAuthorized(string? value) =>
        !string.IsNullOrEmpty(options.WebhookSecret) && value is not null
        && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(value), Encoding.UTF8.GetBytes(options.WebhookSecret));

    public (string PaymentId, string Status)? ReadWebhook(string body)
    {
        ArgumentNullException.ThrowIfNull(body);
        try
        {
            using var json = JsonDocument.Parse(body);
            var root = json.RootElement;
            return root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String
                && root.TryGetProperty("status", out var status) && status.ValueKind == JsonValueKind.String
                ? (id.GetString()!, status.GetString()!.ToUpperInvariant())
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public async Task<TabbySession?> CreateSessionAsync(TabbySessionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var body = new JsonObject
        {
            ["payment"] = new JsonObject
            {
                ["amount"] = Money(request.Amount),
                ["currency"] = request.Currency,
                ["buyer"] = new JsonObject { ["name"] = request.BuyerName, ["phone"] = request.BuyerPhone, ["email"] = request.BuyerEmail },
                ["order"] = new JsonObject
                {
                    ["reference_id"] = request.Reference,
                    ["items"] = new JsonArray([.. request.Items.Select(i => (JsonNode)new JsonObject
                    {
                        ["title"] = i.Title, ["quantity"] = i.Quantity, ["unit_price"] = Money(i.UnitPrice), ["reference_id"] = i.Reference,
                    })]),
                },
            },
            ["lang"] = request.Language == "ar" ? "ar" : "en",
            ["merchant_code"] = options.MerchantCode,
            ["merchant_urls"] = new JsonObject
            {
                ["success"] = options.SuccessUrl.AbsoluteUri,
                ["cancel"] = options.CancelUrl.AbsoluteUri,
                ["failure"] = options.FailureUrl.AbsoluteUri,
            },
        };
        var (ok, answer) = await SendAsync(HttpMethod.Post, "checkout", body, cancellationToken).ConfigureAwait(false);
        if (!ok || answer is not JsonObject root || root["status"]?.GetValue<string>() is not { } status)
        {
            return null;
        }

        var paymentId = root["payment"]?["id"]?.GetValue<string>();
        var url = root["configuration"]?["available_products"]?["installments"]?[0]?["web_url"]?.GetValue<string>();
        var created = status == "created";
        if (created && (paymentId is null || url is null))
        {
            LogFailure(logger, "checkout", "created session without payment id or web_url");
            return null;
        }

        var kept = JsonSerializer.Serialize(new { id = root["id"]?.GetValue<string>(), status, payment_id = paymentId });
        return new TabbySession(created, paymentId, url, kept);
    }

    public async Task<TabbyPayment?> FindAsync(string paymentId, CancellationToken cancellationToken)
    {
        var (ok, answer) = await SendAsync(HttpMethod.Get, "payments/" + Uri.EscapeDataString(paymentId), null, cancellationToken).ConfigureAwait(false);
        return ok ? Payment(answer) : null;
    }

    public async Task<bool> CaptureAsync(string paymentId, decimal amount, string reference, CancellationToken cancellationToken) =>
        (await SendAsync(HttpMethod.Post, "payments/" + Uri.EscapeDataString(paymentId) + "/captures",
            new JsonObject { ["amount"] = Money(amount), ["reference_id"] = reference }, cancellationToken).ConfigureAwait(false)).Ok;

    public async Task<bool> CloseAsync(string paymentId, CancellationToken cancellationToken) =>
        (await SendAsync(HttpMethod.Post, "payments/" + Uri.EscapeDataString(paymentId) + "/close", new JsonObject(), cancellationToken).ConfigureAwait(false)).Ok;

    public async Task<TabbyRefund> RefundAsync(string paymentId, decimal amount, string reference, CancellationToken cancellationToken)
    {
        var (ok, answer, status) = await SendWithStatusAsync(HttpMethod.Post, "payments/" + Uri.EscapeDataString(paymentId) + "/refunds",
            new JsonObject { ["amount"] = Money(amount), ["reference_id"] = reference }, cancellationToken).ConfigureAwait(false);
        if (ok)
        {
            var refunds = answer?["refunds"] as JsonArray;
            var mine = refunds?.LastOrDefault(r => r?["reference_id"]?.GetValue<string>() == reference) ?? refunds?.LastOrDefault();
            return new TabbyRefund(TabbyRefundOutcome.Succeeded, mine?["id"]?.GetValue<string>());
        }

        return new TabbyRefund(status is >= 400 and < 500 ? TabbyRefundOutcome.Rejected : TabbyRefundOutcome.Retry);
    }

    /// <summary>Only the fields F-06 checks are kept on the payment row (no buyer data).</summary>
    internal static TabbyPayment? Payment(JsonNode? answer)
    {
        try
        {
            if (answer is not JsonObject root || root["id"]?.GetValue<string>() is not { } id || root["status"]?.GetValue<string>() is not { } status
                || root["currency"]?.GetValue<string>() is not { } currency || root["amount"] is not { } amountNode)
            {
                return null;
            }

            var text = amountNode.GetValueKind() == JsonValueKind.Number ? amountNode.ToJsonString() : amountNode.GetValue<string>();
            if (!decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
            {
                return null;
            }

            var upper = status.ToUpperInvariant();
            return new TabbyPayment(id, upper, amount, currency, JsonSerializer.Serialize(new { id, status = upper, amount, currency }));
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static string Money(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    private async Task<(bool Ok, JsonNode? Answer)> SendAsync(HttpMethod method, string path, JsonNode? body, CancellationToken cancellationToken)
    {
        var (ok, answer, _) = await SendWithStatusAsync(method, path, body, cancellationToken).ConfigureAwait(false);
        return (ok, answer);
    }

    private async Task<(bool Ok, JsonNode? Answer, int Status)> SendWithStatusAsync(HttpMethod method, string path, JsonNode? body, CancellationToken cancellationToken)
    {
        if (!Enabled)
        {
            return (false, null, 0);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(options.Timeout);
        try
        {
            using var request = new HttpRequestMessage(method, new Uri(options.BaseUrl, path));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.SecretKey);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            if (body is not null)
            {
                request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
            }

            using var response = await http.CreateClient(TabbyOptions.HttpClientName).SendAsync(request, timeout.Token).ConfigureAwait(false);
            var text = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                LogAnswer(logger, path, (int)response.StatusCode);
                return (false, null, (int)response.StatusCode);
            }

            return (true, text.Length == 0 ? null : JsonNode.Parse(text), (int)response.StatusCode);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException || (e is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            LogFailure(logger, path, e.GetType().Name);
            return (false, null, 0);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Tabby answered {Status} to {Path}")]
    private static partial void LogAnswer(ILogger logger, string path, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Tabby could not be asked ({Path}): {Reason}")]
    private static partial void LogFailure(ILogger logger, string path, string reason);
}
