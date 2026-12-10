using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;

namespace Ewan.Infrastructure.Payments;

/// <summary>Configuration section <c>Payments</c>: what the instalment gateways share (F-06/F-07).</summary>
public sealed class InstallmentOptions
{
    public const string Section = "Payments";

    /// <summary>How often the refund worker runs; zero switches it off (F-06 decision 7).</summary>
    public TimeSpan RefundInterval { get; set; } = TimeSpan.FromSeconds(60);
}

/// <summary>
/// One JSON call to an instalment gateway with its secret as Bearer token. Every failure (timeout, error answer, unreadable
/// body) is logged and answered as "no answer", so no money is ever treated as taken on a guess.
/// </summary>
internal static partial class GatewayHttp
{
    internal sealed record Target(IHttpClientFactory Http, string Client, Uri BaseUrl, string Token, TimeSpan Timeout, ILogger Logger, string Gateway);

    internal static async Task<(bool Ok, JsonNode? Answer, int Status)> SendAsync(Target target, HttpMethod method, string path, JsonNode? body, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(target.Token))
        {
            return (false, null, 0);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(target.Timeout);
        try
        {
            using var request = new HttpRequestMessage(method, new Uri(target.BaseUrl, path));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", target.Token);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            if (body is not null)
            {
                request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
            }

            using var response = await target.Http.CreateClient(target.Client).SendAsync(request, timeout.Token).ConfigureAwait(false);
            var text = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                LogAnswer(target.Logger, target.Gateway, path, (int)response.StatusCode);
                return (false, null, (int)response.StatusCode);
            }

            return (true, text.Length == 0 ? null : JsonNode.Parse(text), (int)response.StatusCode);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException || (e is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            LogFailure(target.Logger, target.Gateway, path, e.GetType().Name);
            return (false, null, 0);
        }
    }

    internal static string Money(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>A money value sent as a JSON number or string; null when it is neither.</summary>
    internal static decimal? Amount(JsonNode? node)
    {
        try
        {
            var text = node?.GetValueKind() switch
            {
                JsonValueKind.Number => node.ToJsonString(),
                JsonValueKind.String => node.GetValue<string>(),
                _ => null,
            };
            return decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>A string property, or null when it is missing or not a string.</summary>
    internal static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    internal static void Failure(ILogger logger, string gateway, string path, string reason) => LogFailure(logger, gateway, path, reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Gateway} answered {Status} to {Path}")]
    private static partial void LogAnswer(ILogger logger, string gateway, string path, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Gateway} could not be asked ({Path}): {Reason}")]
    private static partial void LogFailure(ILogger logger, string gateway, string path, string reason);
}
