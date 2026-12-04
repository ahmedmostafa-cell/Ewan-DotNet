using System.Net;
using System.Text;
using Ewan.Application.SideEffects;

namespace Ewan.Infrastructure.SideEffects;

/// <summary>
/// origin/release <c>send_sms</c>: Guzzle POST of <c>token, src, dests="966".$mobile, body</c> (PHP http_build_query
/// encoding) with a 10 s timeout. 200 → Laravel's success array; any other status throws (Guzzle for 4xx/5xx, PHP's
/// undefined constant <c>fail</c> for another 2xx), as do transport failures — callers decide, as in Laravel.
/// </summary>
public sealed class OurSmsSender(IHttpClientFactory http, LaravelServicesOptions options) : ISmsSender
{
    public async Task<(bool Success, string Message)> SendAsync(string mobile, string message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mobile);
        ArgumentNullException.ThrowIfNull(message);
        if (string.IsNullOrEmpty(options.SmsToken))
        {
            throw new InvalidOperationException("SMS_TOKEN is not configured.");
        }

        var form = string.Join("&", new[] { ("token", options.SmsToken), ("src", options.SmsSource), ("dests", "966" + mobile), ("body", message) }
            .Select(p => UrlEncode(p.Item1) + "=" + UrlEncode(p.Item2)));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        using var content = new StringContent(form, Encoding.UTF8, "application/x-www-form-urlencoded");
        content.Headers.ContentType!.CharSet = null;
        using var response = await http.CreateClient(LaravelServicesOptions.HttpClientName).PostAsync(options.SmsApiUrl, content, timeout.Token).ConfigureAwait(false);
        return response.StatusCode == HttpStatusCode.OK
            ? (true, "SMS sent successfully.")
            : throw new HttpRequestException($"OurSMS answered {(int)response.StatusCode}", null, response.StatusCode);
    }

    /// <summary>PHP <c>urlencode</c>: alphanumerics and <c>-_.</c> kept, space as <c>+</c>, everything else %XX (uppercase).</summary>
    internal static string UrlEncode(string value)
    {
        var b = new StringBuilder();
        foreach (var octet in Encoding.UTF8.GetBytes(value))
        {
            var c = (char)octet;
            b.Append(char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' ? c.ToString()
                : c == ' ' ? "+"
                : "%" + octet.ToString("X2", System.Globalization.CultureInfo.InvariantCulture));
        }

        return b.ToString();
    }
}
