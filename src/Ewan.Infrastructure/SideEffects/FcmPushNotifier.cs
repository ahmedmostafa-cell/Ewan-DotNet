using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ewan.Application.SideEffects;
using Ewan.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ewan.Infrastructure.SideEffects;

/// <summary>
/// origin/release <c>pushFcmNotes</c> + <c>send</c> + <c>getToken</c>: distinct Android then iOS device tokens of the
/// users (new schema <c>devices</c>; tokens are unique there), first-registered first; per token a fresh Google OAuth token (service-account JWT, RS256) and an
/// FCM v1 POST with Laravel's payload; a send counts only on HTTP 200; network failures count 0. An OAuth network failure
/// leaves the bearer empty (Laravel's <c>false</c>). S-055 fix (rev 4): where PHP threw — missing or unreadable
/// credentials, an OAuth answer without <c>access_token</c> — the push is logged and counted as not sent, so a push
/// problem never fails the request whose work already committed (a client's cancelled order answered 500).
/// </summary>
public sealed partial class FcmPushNotifier(AppDbContext db, IHttpClientFactory http, LaravelServicesOptions options, TimeProvider clock, ILogger<FcmPushNotifier> logger)
    : IPushNotifier
{
    public async Task<int?> PushAsync(string? title, string? body, IReadOnlyCollection<ulong> userIds, IReadOnlyDictionary<string, string>? data,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        if (userIds.Count == 0)
        {
            return null;
        }

        var sent = 0;
        foreach (var token in await TokensAsync(userIds, "android", cancellationToken).ConfigureAwait(false))
        {
            sent += await SendAsync(new JsonObject
            {
                ["message"] = new JsonObject
                {
                    ["token"] = token,
                    ["notification"] = new JsonObject { ["title"] = title ?? "", ["body"] = body ?? "" },
                    ["android"] = new JsonObject { ["notification"] = new JsonObject { ["sound"] = "res_audio.mp3", ["channel_id"] = "home_food" } },
                    ["data"] = Data(data, new JsonObject { ["click_action"] = "FLUTTER_NOTIFICATION_CLICK" }),
                },
            }, cancellationToken).ConfigureAwait(false);
        }

        foreach (var token in await TokensAsync(userIds, "ios", cancellationToken).ConfigureAwait(false))
        {
            var message = new JsonObject
            {
                ["message"] = new JsonObject
                {
                    ["token"] = token,
                    ["notification"] = new JsonObject { ["title"] = title ?? "", ["body"] = body ?? "" },
                    ["apns"] = new JsonObject { ["payload"] = new JsonObject { ["aps"] = new JsonObject { ["sound"] = "notification_sound.mp3", ["channel_id"] = "home_food" } } },
                },
            };
            if (data is { Count: > 0 })
            {
                message["message"]!["data"] = Data(data, new JsonObject());
            }

            sent += await SendAsync(message, cancellationToken).ConfigureAwait(false);
        }

        return sent;
    }

    /// <summary>The message's <c>data</c>: <paramref name="seed"/> plus the notification's keys.</summary>
    private static JsonObject Data(IReadOnlyDictionary<string, string>? data, JsonObject seed)
    {
        foreach (var (key, value) in data ?? new Dictionary<string, string>())
        {
            seed[key] = value;
        }

        return seed;
    }

    private async Task<List<string>> TokensAsync(IReadOnlyCollection<ulong> userIds, string type, CancellationToken cancellationToken)
    {
        var ids = userIds.Where(id => id <= long.MaxValue).Select(id => (long)id).ToList();
        return await db.Devices.AsNoTracking()
            .Where(d => ids.Contains(d.UserId) && d.Type == type)
            .OrderBy(d => d.Id)
            .Select(d => d.DeviceToken)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<int> SendAsync(JsonObject payload, CancellationToken cancellationToken)
    {
        string bearer;
        try
        {
            bearer = await AccessTokenAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is InvalidOperationException or FormatException or JsonException or ArgumentException or CryptographicException)
        {
            PushSkipped(logger, e);
            return 0;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, options.FcmUrl)
        {
            Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bearer);
        try
        {
            using var response = await http.CreateClient(LaravelServicesOptions.HttpClientName).SendAsync(request, cancellationToken).ConfigureAwait(false);
            return response.StatusCode == HttpStatusCode.OK ? 1 : 0;
        }
        catch (HttpRequestException)
        {
            return 0; // curl_exec false: logged and counted as a failure
        }
    }

    /// <summary><c>getToken()</c>: "" when the OAuth call fails at the transport (Laravel's false).</summary>
    private async Task<string> AccessTokenAsync(CancellationToken cancellationToken)
    {
        var key = JsonNode.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(options.FirebaseCredentials)))!;
        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        var header = Base64Url(Encoding.UTF8.GetBytes("""{"alg":"RS256","typ":"JWT"}"""));
        var claims = Base64Url(Encoding.UTF8.GetBytes(new JsonObject
        {
            ["iss"] = (string)key["client_email"]!,
            ["scope"] = "https://www.googleapis.com/auth/firebase.messaging",
            ["aud"] = "https://oauth2.googleapis.com/token",
            ["exp"] = now + 3600,
            ["iat"] = now,
        }.ToJsonString()));
        using var rsa = RSA.Create();
        rsa.ImportFromPem((string)key["private_key"]!);
        var signature = Base64Url(rsa.SignData(Encoding.UTF8.GetBytes(header + "." + claims), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        using var form = new FormUrlEncodedContent([new("grant_type", "urn:ietf:params:oauth:grant-type:jwt-bearer"), new("assertion", header + "." + claims + "." + signature)]);
        try
        {
            using var response = await http.CreateClient(LaravelServicesOptions.HttpClientName).PostAsync(options.OAuthUrl, form, cancellationToken).ConfigureAwait(false);
            var json = JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
            return (string?)json?["access_token"] ?? throw new InvalidOperationException("Undefined array key \"access_token\"");
        }
        catch (HttpRequestException)
        {
            return "";
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("Undefined array key \"access_token\"");
        }
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');

    [LoggerMessage(Level = LogLevel.Warning, Message = "FCM push not sent: the Firebase credentials or the OAuth answer are unusable")]
    private static partial void PushSkipped(ILogger logger, Exception exception);
}
