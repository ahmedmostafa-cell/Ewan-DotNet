using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using Ewan.Application.Payments;
using Microsoft.Extensions.Logging;

namespace Ewan.Infrastructure.Payments;

/// <summary>
/// Configuration section <c>Tap</c> (environment <c>Tap__SecretKey</c>, …). The secret key is the owner's (BA-04) and is
/// never committed: empty means "verification off" (Q-04 decision 1).
/// </summary>
public sealed class TapOptions
{
    public const string Section = "Tap";

    public const string HttpClientName = "tap";

    /// <summary>Tap's secret API key (<c>sk_…</c>); empty = payments are trusted and flagged for review, as before Q-04.</summary>
    public string SecretKey { get; set; } = "";

    /// <summary>Tap API base address (charges are <c>{BaseUrl}charges/{id}</c>).</summary>
    public Uri BaseUrl { get; set; } = new("https://api.tap.company/v2/");

    /// <summary>The currency the Flutter app charges in (<c>go_sell_service.dart</c> <c>transactionCurrency: "SAR"</c>).</summary>
    public string Currency { get; set; } = "SAR";

    /// <summary>How long one charge lookup may take before the payment counts as unverified.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);
}

/// <summary>
/// <c>GET {BaseUrl}charges/{id}</c> with the secret key as Bearer token (Tap "Retrieve a charge"). Any failure — an id that
/// is not a Tap id or that Tap does not know, an error answer, a timeout, a body without <c>id</c>/<c>status</c>/<c>amount</c>/<c>currency</c> — is
/// logged and answered as "no charge", so the payment is refused rather than trusted.
/// </summary>
public sealed partial class TapGateway(IHttpClientFactory http, TapOptions options, ILogger<TapGateway> logger) : ITapGateway
{
    public bool Enabled => !string.IsNullOrWhiteSpace(options.SecretKey);

    public string Currency => options.Currency;

    public async Task<TapCharge?> FindChargeAsync(string chargeId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(chargeId);
        if (!Enabled || !ChargeId().IsMatch(chargeId))
        {
            return null;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(options.Timeout);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(options.BaseUrl, "charges/" + chargeId));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.SecretKey);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            using var response = await http.CreateClient(TapOptions.HttpClientName).SendAsync(request, timeout.Token).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                LogAnswer(logger, chargeId, (int)response.StatusCode);
                return null;
            }

            return Parse(body);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            LogFailure(logger, chargeId, e.GetType().Name);
            return null;
        }
        catch (JsonException)
        {
            LogFailure(logger, chargeId, "unreadable body");
            return null;
        }
    }

    /// <summary>The charge fields Q-04 checks; null when one is missing or has the wrong type.</summary>
    internal static TapCharge? Parse(string body)
    {
        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String
            || !root.TryGetProperty("status", out var status) || status.ValueKind != JsonValueKind.String
            || !root.TryGetProperty("currency", out var currency) || currency.ValueKind != JsonValueKind.String
            || !root.TryGetProperty("amount", out var amount) || !Amount(amount, out var value))
        {
            return null;
        }

        // Only the checked fields are kept on the payment row (no card or customer data).
        var kept = JsonSerializer.Serialize(new { id = id.GetString(), status = status.GetString(), amount = value, currency = currency.GetString() });
        return new TapCharge(id.GetString()!, status.GetString()!, value, currency.GetString()!, kept);
    }

    private static bool Amount(JsonElement element, out decimal value)
    {
        value = 0;
        return element.ValueKind switch
        {
            JsonValueKind.Number => element.TryGetDecimal(out value),
            JsonValueKind.String => decimal.TryParse(element.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out value),
            _ => false,
        };
    }

    /// <summary>Tap ids (<c>chg_…</c>, <c>tok_…</c>, <c>src_…</c>) are letters, digits, <c>_</c> and <c>-</c>; anything else is never sent with the key.</summary>
    [GeneratedRegex(@"^[A-Za-z0-9_-]{1,128}\z")]
    private static partial Regex ChargeId();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Tap answered {Status} for charge {ChargeId}")]
    private static partial void LogAnswer(ILogger logger, string chargeId, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Tap lookup of charge {ChargeId} failed: {Reason}")]
    private static partial void LogFailure(ILogger logger, string chargeId, string reason);
}
