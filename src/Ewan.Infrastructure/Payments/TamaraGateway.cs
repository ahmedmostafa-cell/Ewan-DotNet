using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ewan.Application.Payments;
using Microsoft.Extensions.Logging;
using static Ewan.Infrastructure.Payments.GatewayHttp;

namespace Ewan.Infrastructure.Payments;

/// <summary>
/// Configuration section <c>Tamara</c> (environment <c>Tamara__ApiToken</c>, …). The keys are the owner's (BA-06) and are
/// never committed: an empty API token means Tamara is not offered (F-07 decision 1).
/// </summary>
public sealed class TamaraOptions
{
    public const string Section = "Tamara";

    public const string HttpClientName = "tamara";

    public string ApiToken { get; set; } = "";

    /// <summary>The key Tamara signs its notification tokens with (HS256).</summary>
    public string NotificationKey { get; set; } = "";

    public Uri BaseUrl { get; set; } = new("https://api.tamara.co/");

    public string Currency { get; set; } = "SAR";

    public string CountryCode { get; set; } = "SA";

    public int Instalments { get; set; } = 3;

    public Uri SuccessUrl { get; set; } = new("https://ewan.sa/payments/tamara/success");

    public Uri CancelUrl { get; set; } = new("https://ewan.sa/payments/tamara/cancel");

    public Uri FailureUrl { get; set; } = new("https://ewan.sa/payments/tamara/failure");

    /// <summary>Where Tamara posts its notifications (the API's <c>/api/webhooks/tamara</c>).</summary>
    public Uri? NotificationUrl { get; set; }

    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);
}

/// <summary>
/// Tamara's API (F-07): checkout session, order lookup, authorise + capture, cancel, simplified refund. An approved order
/// must be authorised by the merchant before it can be captured; <see cref="CaptureAsync"/> does both.
/// </summary>
public sealed class TamaraGateway(IHttpClientFactory http, TamaraOptions options, TimeProvider clock, ILogger<TamaraGateway> logger) : IInstallmentGateway
{
    private Target Api => new(http, TamaraOptions.HttpClientName, options.BaseUrl, options.ApiToken, options.Timeout, logger, "Tamara");

    public string Name => "tamara";

    public bool Enabled => !string.IsNullOrWhiteSpace(options.ApiToken);

    public string Currency => options.Currency;

    /// <summary>
    /// Decision 5: Tamara sends a JWT (<c>tamaraToken</c> query parameter or <c>Authorization: Bearer</c>) signed HS256 with
    /// the notification key; the signature must match and the token must not be expired.
    /// </summary>
    public bool WebhookAuthorized(Func<string, string?> header, Func<string, string?> query)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(query);
        var bearer = header("Authorization");
        var token = query("tamaraToken") is { Length: > 0 } fromQuery ? fromQuery
            : bearer is not null && bearer.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? bearer[7..].Trim() : null;
        return !string.IsNullOrEmpty(options.NotificationKey) && token is not null && ValidToken(token, options.NotificationKey, clock.GetUtcNow());
    }

    internal static bool ValidToken(string token, string key, DateTimeOffset now)
    {
        var parts = token.Split('.');
        if (parts.Length != 3)
        {
            return false;
        }

        try
        {
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(key));
            var expected = hmac.ComputeHash(Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]));
            if (!CryptographicOperations.FixedTimeEquals(expected, Base64Url(parts[2])))
            {
                return false;
            }

            var header = JsonNode.Parse(Base64Url(parts[0])) as JsonObject;
            var payload = JsonNode.Parse(Base64Url(parts[1])) as JsonObject;
            var expires = payload?["exp"] is JsonValue exp && exp.TryGetValue<long>(out var seconds) ? DateTimeOffset.FromUnixTimeSeconds(seconds) : (DateTimeOffset?)null;
            return Text(header?["alg"]) == "HS256" && (expires is null || expires > now);
        }
        catch (Exception e) when (e is FormatException or JsonException)
        {
            return false;
        }
    }

    private static byte[] Base64Url(string value)
    {
        var padded = value.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(padded.PadRight(padded.Length + ((4 - (padded.Length % 4)) % 4), '='));
    }

    public (string PaymentId, string Status)? ReadWebhook(string body)
    {
        ArgumentNullException.ThrowIfNull(body);
        try
        {
            var root = JsonNode.Parse(body) as JsonObject;
            return Text(root?["order_id"]) is { } id && Text(root?["order_status"]) is { } status ? (id, status.ToUpperInvariant()) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public async Task<InstallmentSession?> CreateSessionAsync(InstallmentSessionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        JsonObject Money(decimal amount) => new() { ["amount"] = GatewayHttp.Money(amount), ["currency"] = request.Currency };
        var names = request.BuyerName.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        var (first, last) = (names.FirstOrDefault() ?? "-", names.Length > 1 ? names[1] : "-");
        var body = new JsonObject
        {
            ["order_reference_id"] = request.Reference,
            ["total_amount"] = Money(request.Amount),
            ["description"] = "Ewan " + request.Reference,
            ["country_code"] = options.CountryCode,
            ["payment_type"] = "PAY_BY_INSTALMENTS",
            ["instalments"] = options.Instalments,
            ["locale"] = request.Language == "ar" ? "ar_SA" : "en_US",
            ["items"] = new JsonArray([.. request.Items.Select(i => (JsonNode)new JsonObject
            {
                ["reference_id"] = i.Reference, ["type"] = "Physical", ["name"] = i.Title, ["sku"] = i.Reference, ["quantity"] = i.Quantity,
                ["total_amount"] = Money(i.UnitPrice * i.Quantity),
            })]),
            ["consumer"] = new JsonObject { ["first_name"] = first, ["last_name"] = last, ["phone_number"] = request.BuyerPhone, ["email"] = request.BuyerEmail },
            ["shipping_address"] = new JsonObject
            {
                ["first_name"] = first,
                ["last_name"] = last,
                ["line1"] = request.ShippingLine,
                ["city"] = request.ShippingCity,
                ["country_code"] = options.CountryCode,
            },
            ["tax_amount"] = Money(0),
            ["shipping_amount"] = Money(0),
            ["merchant_url"] = new JsonObject
            {
                ["success"] = options.SuccessUrl.AbsoluteUri,
                ["failure"] = options.FailureUrl.AbsoluteUri,
                ["cancel"] = options.CancelUrl.AbsoluteUri,
                ["notification"] = options.NotificationUrl?.AbsoluteUri,
            },
        };
        var (ok, answer, status) = await SendAsync(Api, HttpMethod.Post, "checkout", body, cancellationToken).ConfigureAwait(false);

        // Tamara refuses an ineligible buyer or basket with a 4xx: a rejection, not an outage.
        if (!ok)
        {
            return status is >= 400 and < 500 ? new InstallmentSession(false, null, null, JsonSerializer.Serialize(new { status })) : null;
        }

        var orderId = Text(answer?["order_id"]);
        var url = Text(answer?["checkout_url"]);
        if (orderId is null || url is null)
        {
            Failure(logger, "Tamara", "checkout", "answer without order_id or checkout_url");
            return null;
        }

        return new InstallmentSession(true, orderId, url, JsonSerializer.Serialize(new { order_id = orderId, checkout_id = Text(answer?["checkout_id"]), status = Text(answer?["status"]) }));
    }

    public async Task<InstallmentPayment?> FindAsync(string paymentId, CancellationToken cancellationToken)
    {
        var (ok, answer, _) = await SendAsync(Api, HttpMethod.Get, "merchants/orders/" + Uri.EscapeDataString(paymentId), null, cancellationToken).ConfigureAwait(false);
        return ok ? Payment(answer) : null;
    }

    /// <summary>Authorises the approved order (Tamara answers an error for one already authorised — ignored), then captures it.</summary>
    public async Task<bool> CaptureAsync(string paymentId, decimal amount, string reference, CancellationToken cancellationToken)
    {
        await SendAsync(Api, HttpMethod.Post, "orders/" + Uri.EscapeDataString(paymentId) + "/authorise", new JsonObject(), cancellationToken).ConfigureAwait(false);
        var body = new JsonObject
        {
            ["order_id"] = paymentId,
            ["total_amount"] = new JsonObject { ["amount"] = GatewayHttp.Money(amount), ["currency"] = options.Currency },
            ["shipping_info"] = new JsonObject { ["shipped_at"] = clock.GetUtcNow().ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture), ["shipping_company"] = "Ewan" },
        };
        return (await SendAsync(Api, HttpMethod.Post, "payments/capture", body, cancellationToken).ConfigureAwait(false)).Ok;
    }

    public async Task<bool> CloseAsync(string paymentId, decimal amount, CancellationToken cancellationToken) =>
        (await SendAsync(Api, HttpMethod.Post, "orders/" + Uri.EscapeDataString(paymentId) + "/cancel",
            new JsonObject { ["total_amount"] = new JsonObject { ["amount"] = GatewayHttp.Money(amount), ["currency"] = options.Currency } }, cancellationToken)
            .ConfigureAwait(false)).Ok;

    public async Task<InstallmentRefund> RefundAsync(string paymentId, decimal amount, string reference, CancellationToken cancellationToken)
    {
        var (ok, answer, status) = await SendAsync(Api, HttpMethod.Post, "payments/simplified-refund/" + Uri.EscapeDataString(paymentId),
            new JsonObject
            {
                ["total_amount"] = new JsonObject { ["amount"] = GatewayHttp.Money(amount), ["currency"] = options.Currency },
                ["comment"] = reference,
            }, cancellationToken).ConfigureAwait(false);
        return ok
            ? new InstallmentRefund(RefundOutcome.Succeeded, Text(answer?["refund_id"]))
            : new InstallmentRefund(status is >= 400 and < 500 ? RefundOutcome.Rejected : RefundOutcome.Retry);
    }

    /// <summary>
    /// Tamara's order statuses: approved/authorised may be captured; fully/partially captured or refunded were captured;
    /// declined/expired/canceled failed; the rest (new) pending.
    /// </summary>
    internal static InstallmentPayment? Payment(JsonNode? answer)
    {
        if (answer is not JsonObject root || Text(root["order_id"]) is not { } id || Text(root["status"]) is not { } status
            || Text(root["total_amount"]?["currency"]) is not { } currency || Amount(root["total_amount"]?["amount"]) is not { } amount)
        {
            return null;
        }

        var lower = status.ToLowerInvariant();
        var state = lower switch
        {
            "approved" or "authorised" => InstallmentState.Authorized,
            "fully_captured" or "partially_captured" or "fully_refunded" or "partially_refunded" => InstallmentState.Captured,
            "declined" or "expired" or "canceled" => InstallmentState.Failed,
            _ => InstallmentState.Pending,
        };
        return new InstallmentPayment(id, state, amount, currency, JsonSerializer.Serialize(new { order_id = id, status = lower, amount, currency }));
    }
}
