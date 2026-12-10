using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ewan.Application.Payments;
using Microsoft.Extensions.Logging;
using static Ewan.Infrastructure.Payments.GatewayHttp;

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
}

/// <summary>Tabby's payments API v2 (F-06): sessions, payments, captures, close, refunds.</summary>
public sealed class TabbyGateway(IHttpClientFactory http, TabbyOptions options, ILogger<TabbyGateway> logger) : IInstallmentGateway
{
    private Target Api => new(http, TabbyOptions.HttpClientName, options.BaseUrl, options.SecretKey, options.Timeout, logger, "Tabby");

    public string Name => "tabby";

    public bool Enabled => !string.IsNullOrWhiteSpace(options.SecretKey);

    public string Currency => options.Currency;

    /// <summary>Decision 5: the header registered with the webhook carries the secret (constant-time comparison).</summary>
    public bool WebhookAuthorized(Func<string, string?> header, Func<string, string?> query)
    {
        ArgumentNullException.ThrowIfNull(header);
        var value = header(options.WebhookHeader);
        return !string.IsNullOrEmpty(options.WebhookSecret) && !string.IsNullOrEmpty(value)
            && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(value), Encoding.UTF8.GetBytes(options.WebhookSecret));
    }

    public (string PaymentId, string Status)? ReadWebhook(string body)
    {
        ArgumentNullException.ThrowIfNull(body);
        try
        {
            var root = JsonNode.Parse(body) as JsonObject;
            return Text(root?["id"]) is { } id && Text(root?["status"]) is { } status ? (id, status.ToUpperInvariant()) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public async Task<InstallmentSession?> CreateSessionAsync(InstallmentSessionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var body = new JsonObject
        {
            ["payment"] = new JsonObject
            {
                ["amount"] = Money(request.Amount),
                ["currency"] = request.Currency,
                ["buyer"] = new JsonObject { ["name"] = request.BuyerName, ["phone"] = request.BuyerPhone, ["email"] = request.BuyerEmail },
                ["shipping_address"] = new JsonObject { ["address"] = request.ShippingLine, ["city"] = request.ShippingCity },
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
        var (ok, answer, _) = await SendAsync(Api, HttpMethod.Post, "checkout", body, cancellationToken).ConfigureAwait(false);
        if (!ok || answer is not JsonObject root || Text(root["status"]) is not { } status)
        {
            return null;
        }

        var paymentId = Text(root["payment"]?["id"]);
        var url = Text(root["configuration"]?["available_products"]?["installments"]?[0]?["web_url"]);
        var created = status == "created";
        if (created && (paymentId is null || url is null))
        {
            Failure(logger, "Tabby", "checkout", "created session without payment id or web_url");
            return null;
        }

        return new InstallmentSession(created, paymentId, url, JsonSerializer.Serialize(new { id = Text(root["id"]), status, payment_id = paymentId }));
    }

    public async Task<InstallmentPayment?> FindAsync(string paymentId, CancellationToken cancellationToken)
    {
        var (ok, answer, _) = await SendAsync(Api, HttpMethod.Get, "payments/" + Uri.EscapeDataString(paymentId), null, cancellationToken).ConfigureAwait(false);
        return ok ? Payment(answer) : null;
    }

    public async Task<bool> CaptureAsync(string paymentId, decimal amount, string reference, CancellationToken cancellationToken) =>
        (await SendAsync(Api, HttpMethod.Post, "payments/" + Uri.EscapeDataString(paymentId) + "/captures",
            new JsonObject { ["amount"] = Money(amount), ["reference_id"] = reference }, cancellationToken).ConfigureAwait(false)).Ok;

    public async Task<bool> CloseAsync(string paymentId, decimal amount, CancellationToken cancellationToken) =>
        (await SendAsync(Api, HttpMethod.Post, "payments/" + Uri.EscapeDataString(paymentId) + "/close", new JsonObject(), cancellationToken).ConfigureAwait(false)).Ok;

    public async Task<InstallmentRefund> RefundAsync(string paymentId, decimal amount, string reference, CancellationToken cancellationToken)
    {
        var (ok, answer, status) = await SendAsync(Api, HttpMethod.Post, "payments/" + Uri.EscapeDataString(paymentId) + "/refunds",
            new JsonObject { ["amount"] = Money(amount), ["reference_id"] = reference }, cancellationToken).ConfigureAwait(false);
        if (ok)
        {
            var refunds = answer?["refunds"] as JsonArray;
            var mine = refunds?.LastOrDefault(r => Text(r?["reference_id"]) == reference) ?? refunds?.LastOrDefault();
            return new InstallmentRefund(RefundOutcome.Succeeded, Text(mine?["id"]));
        }

        return new InstallmentRefund(status is >= 400 and < 500 ? RefundOutcome.Rejected : RefundOutcome.Retry);
    }

    /// <summary>Tabby's statuses: AUTHORIZED may be captured, CLOSED is captured, REJECTED/EXPIRED failed, the rest (CREATED) pending.</summary>
    internal static InstallmentPayment? Payment(JsonNode? answer)
    {
        if (answer is not JsonObject root || Text(root["id"]) is not { } id || Text(root["status"]) is not { } status
            || Text(root["currency"]) is not { } currency || Amount(root["amount"]) is not { } amount)
        {
            return null;
        }

        var upper = status.ToUpperInvariant();
        var state = upper switch
        {
            "AUTHORIZED" => InstallmentState.Authorized,
            "CLOSED" => InstallmentState.Captured,
            "REJECTED" or "EXPIRED" => InstallmentState.Failed,
            _ => InstallmentState.Pending,
        };
        return new InstallmentPayment(id, state, amount, currency, JsonSerializer.Serialize(new { id, status = upper, amount, currency }));
    }
}
