using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ewan.Application.RateLimiting;
using Ewan.Golden;
using Ewan.Infrastructure.Identity;
using Ewan.Infrastructure.RateLimiting;

namespace Ewan.GoldenRecorder;

/// <summary>
/// Design D26 alternating-runtime test against the real Laravel image with <c>CACHE_DRIVER=redis</c>: Laravel's
/// <c>throttle:api</c> and .NET's <see cref="LaravelRateLimiter"/> share one counter; the 61st hit in a minute is refused
/// by both; on a public route a valid bearer token still counts per IP (identity at throttle time). Writes
/// tests/Ewan.ContractTests/RateLimiting/rate-limit-protocol.evidence.json; exit code 1 on any failed check.
/// </summary>
internal static class RateLimitProtocol
{
    private const string AuthRoute = "api/client/count_of_values";
    private const string PublicRoute = "api/client/countries";

    public static async Task<int> RunAsync(LaravelTarget laravel, string repo, string seedSql, CancellationToken ct)
    {
        var checks = new JsonArray();
        var failures = 0;
        void Check(string name, object? expected, object? actual)
        {
            var pass = Equals(expected, actual);
            failures += pass ? 0 : 1;
            checks.Add(new JsonObject { ["check"] = name, ["expected"] = expected?.ToString(), ["actual"] = actual?.ToString(), ["pass"] = pass });
            Console.WriteLine($"{(pass ? "PASS" : "FAIL")} {name}: expected {expected}, got {actual}");
        }

        await laravel.ReplaceLaravelAsync("redis-cache", _ => { }, new Dictionary<string, string> { ["CACHE_DRIVER"] = "redis" }, ct).ConfigureAwait(false);
        await laravel.ResetAsync(seedSql, ct).ConfigureAwait(false);
        var options = new LaravelRedisOptions { RedisPrefix = "laravel_database_", CachePrefix = "laravel_cache", CacheDatabase = 1 };
        var limiter = new LaravelRateLimiter(new RedisRateLimitStore(laravel.Redis, options, TimeProvider.System));
        var token = await LoginAsync(laravel, repo, ct).ConfigureAwait(false);

        // Authenticated route: counter of user 3 shared by both runtimes. Login itself is a public route (per IP).
        var (status, remaining) = await GetAsync(laravel, AuthRoute, token, ct).ConfigureAwait(false);
        Check("laravel #1 on auth route", (200, "59"), (status, remaining));
        for (var i = 0; i < 20; i++)
        {
            await limiter.AttemptAsync("3", ct).ConfigureAwait(false);
        }

        (status, remaining) = await GetAsync(laravel, AuthRoute, token, ct).ConfigureAwait(false);
        Check("laravel sees .NET hits (1 + 20 + 1)", (200, "38"), (status, remaining));
        Check(".NET sees Laravel hits", 38L, await limiter.RemainingAsync("3", ct).ConfigureAwait(false));
        for (var i = 0; i < 37; i++)
        {
            await limiter.AttemptAsync("3", ct).ConfigureAwait(false);
        }

        (status, remaining) = await GetAsync(laravel, AuthRoute, token, ct).ConfigureAwait(false);
        Check("laravel 60th hit allowed", (200, "0"), (status, remaining));
        (status, remaining) = await GetAsync(laravel, AuthRoute, token, ct).ConfigureAwait(false);
        Check("laravel 61st hit refused as 403 without limit headers", (403, (string?)null), (status, remaining));
        Check(".NET refuses the shared exhausted counter", false, await limiter.AttemptAsync("3", ct).ConfigureAwait(false));

        // Public route with the same valid token: counted per IP, so it still passes.
        (status, remaining) = await GetAsync(laravel, PublicRoute, token, ct).ConfigureAwait(false);
        Check("public route with bearer counts per IP, not per user", 200, status);

        var db = laravel.Redis.GetDatabase(1);
        var key = options.CacheKey(LaravelRateLimiter.Key("3"));
        Check("§5.4: counter key holds a raw integer", "60", (string?)await db.StringGetAsync(key));
        var timer = (string?)await db.StringGetAsync(key + ":timer");
        Check("§5.4: timer holds a raw unix time", true, long.TryParse(timer, out var at) && at > DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        var ttl = await db.KeyTimeToLiveAsync(key);
        Check("§5.4: counter expires within the decay", true, ttl is { TotalSeconds: > 0 and <= 60 });

        var evidence = new JsonObject
        {
            ["laravelRef"] = laravel.LaravelRef,
            ["recordedAtUtc"] = DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            ["userCounterKey"] = key,
            ["checks"] = checks,
            ["failures"] = failures,
        };
        var path = Path.Combine(repo, "tests", "Ewan.ContractTests", "RateLimiting", "rate-limit-protocol.evidence.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, evidence.ToJsonString(new JsonSerializerOptions(JsonSerializerOptions.Default) { WriteIndented = true, NewLine = "\n" }) + "\n", ct).ConfigureAwait(false);
        Console.WriteLine($"{checks.Count - failures}/{checks.Count} checks passed → {Path.GetRelativePath(repo, path)}");
        return failures == 0 ? 0 : 1;
    }

    private static async Task<(int Status, string? Remaining)> GetAsync(LaravelTarget laravel, string path, string token, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Host = RecordingEnvironment.Host;
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await laravel.Http.SendAsync(request, ct).ConfigureAwait(false);
        return ((int)response.StatusCode, response.Headers.TryGetValues("X-RateLimit-Remaining", out var values) ? values.First() : null);
    }

    private static async Task<string> LoginAsync(LaravelTarget laravel, string repo, CancellationToken ct)
    {
        var scenario = GoldenFiles.ReadScenario(Path.Combine(repo, "tests", "Ewan.ContractTests", "Goldens", "S-026", "client-login", "login-phone-ok.scenario.json"));
        using var form = new MultipartFormDataContent();
        foreach (var field in scenario.Steps[0].Form!)
        {
            form.Add(new StringContent(field.Value), field.Name);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "api/client/login") { Content = form };
        request.Headers.Host = RecordingEnvironment.Host;
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        using var response = await laravel.Http.SendAsync(request, ct).ConfigureAwait(false);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false))!;
        return (string?)body["data"]?["token"] ?? throw new InvalidOperationException($"login failed: {(int)response.StatusCode}");
    }
}
