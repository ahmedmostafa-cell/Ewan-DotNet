using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ewan.Application.Identity;
using Ewan.Golden;
using Ewan.Infrastructure.Identity;
using StackExchange.Redis;

namespace Ewan.GoldenRecorder;

/// <summary>
/// Design D11 container-replacement test, run against the real Laravel <c>origin/release</c> image and .NET's
/// <see cref="RedisRevocationStore"/>: old container (file cache) revokes a token → export script → replacement
/// container with the laravel-compat storage and Redis cache → revocations honoured both ways; tokens accepted both
/// ways. Writes tests/Ewan.ContractTests/Identity/revocation-protocol.evidence.json; exit code 1 on any failed check.
/// Test credentials only (seed "full" client 3, golden-recording secret).
/// </summary>
internal static class IdentityProtocol
{
    private const string ClientId = "3";
    private const string AuthRoute = "api/client/count_of_values";

    public static async Task<int> RunAsync(LaravelTarget laravel, string repo, string seedSql, CancellationToken ct)
    {
        var checks = new JsonArray();
        var failures = 0;
        void Check(string name, object? expected, object? actual)
        {
            var pass = Equals(expected, actual);
            failures += pass ? 0 : 1;
            checks.Add(new JsonObject { ["check"] = name, ["expected"] = JsonValue.Create(expected), ["actual"] = JsonValue.Create(actual), ["pass"] = pass });
            Console.WriteLine($"{(pass ? "PASS" : "FAIL")} {name}: expected {expected}, got {actual}");
        }

        await laravel.ResetAsync(seedSql, ct).ConfigureAwait(false);
        var store = new RedisRevocationStore(laravel.Redis, new LaravelRedisOptions { RedisPrefix = "laravel_database_", CachePrefix = "laravel_cache", CacheDatabase = 1 });

        // Old container: tymon file-cache blacklist (today's production).
        var t1 = await LoginAsync(laravel, repo, ct).ConfigureAwait(false);
        Check("old: fresh token accepted", 200, await StatusAsync(laravel, t1, ct).ConfigureAwait(false));
        Check("old: logout", 200, await LogoutAsync(laravel, t1, ct).ConfigureAwait(false));
        Check("old: logged-out token rejected (file blacklist)", 401, await StatusAsync(laravel, t1, ct).ConfigureAwait(false));

        // Step 1: export, twice (idempotent).
        var script = await File.ReadAllBytesAsync(Path.Combine(repo, "laravel-compat", "scripts", "export-jwt-blacklist.php"), ct).ConfigureAwait(false);
        await laravel.CopyAsync(script, "/tmp/export-jwt-blacklist.php", ct).ConfigureAwait(false);
        var export1 = await laravel.ExecAsync(["php", "/tmp/export-jwt-blacklist.php", "/var/www/html"], ct).ConfigureAwait(false);
        var export2 = await laravel.ExecAsync(["php", "/tmp/export-jwt-blacklist.php", "/var/www/html"], ct).ConfigureAwait(false);
        Check("export: exit code", 0L, export1.ExitCode);
        Check("export: idempotent", export1.Stdout.Trim(), export2.Stdout.Trim());
        Check(".NET: legacy revocation visible after export", true, await store.IsRevokedAsync(Jti(t1), ct).ConfigureAwait(false));

        // Step 2: replace the container with the compat storage + Redis cache.
        var storage = await File.ReadAllTextAsync(Path.Combine(repo, "laravel-compat", "app", "Support", "EwanJwtBlacklistStorage.php"), ct).ConfigureAwait(false);
        await laravel.ReplaceLaravelAsync("jwt-compat", context =>
        {
            Directory.CreateDirectory(Path.Combine(context, "app", "Support"));
            File.WriteAllText(Path.Combine(context, "app", "Support", "EwanJwtBlacklistStorage.php"), storage);
            var config = Path.Combine(context, "config", "jwt.php");
            var text = File.ReadAllText(config);
            const string original = @"Tymon\JWTAuth\Providers\Storage\Illuminate::class";
            if (!text.Contains(original, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("config/jwt.php storage line not found");
            }

            File.WriteAllText(config, text.Replace(original, @"App\Support\EwanJwtBlacklistStorage::class", StringComparison.Ordinal));
        }, new Dictionary<string, string> { ["CACHE_DRIVER"] = "redis" }, ct).ConfigureAwait(false);

        Check("new: legacy-revoked token rejected", 401, await StatusAsync(laravel, t1, ct).ConfigureAwait(false));

        var t2 = await LoginAsync(laravel, repo, ct).ConfigureAwait(false);
        Check("new: fresh token accepted", 200, await StatusAsync(laravel, t2, ct).ConfigureAwait(false));
        Check(".NET: fresh Laravel token not revoked", false, await store.IsRevokedAsync(Jti(t2), ct).ConfigureAwait(false));
        Check("new: logout", 200, await LogoutAsync(laravel, t2, ct).ConfigureAwait(false));
        Check("new: logged-out token rejected", 401, await StatusAsync(laravel, t2, ct).ConfigureAwait(false));
        Check(".NET: Laravel revocation visible", true, await store.IsRevokedAsync(Jti(t2), ct).ConfigureAwait(false));
        var db = laravel.Redis.GetDatabase(1);
        var physical = (string)(await db.StringGetAsync(store.RevokedKey(Jti(t2))).ConfigureAwait(false))!;
        Check("§5.4: physical value of Laravel's revocation", RedisRevocationStore.ForeverValue, physical ?? "<missing>");

        var t3 = await LoginAsync(laravel, repo, ct).ConfigureAwait(false);
        await store.RevokeAsync(Jti(t3), ct).ConfigureAwait(false);
        Check("new: token revoked by .NET rejected by Laravel", 401, await StatusAsync(laravel, t3, ct).ConfigureAwait(false));

        var dotnetToken = LaravelJwt.Encode(
            LaravelJwt.UserClaims(RecordingEnvironment.AppUrl + "/api/client/login", ulong.Parse(ClientId, System.Globalization.CultureInfo.InvariantCulture), DateTimeOffset.UtcNow.AddSeconds(-5), LaravelJwt.NewJti()),
            RecordingEnvironment.JwtSecret);
        Check("new: .NET-issued token accepted by Laravel", 200, await StatusAsync(laravel, dotnetToken, ct).ConfigureAwait(false));
        Check(".NET: Laravel-issued token valid", true, LaravelJwt.Decode(t3, RecordingEnvironment.JwtSecret, DateTimeOffset.UtcNow).Valid);

        var keys = laravel.Redis.GetServers()[0].Keys(1, "*ewan:jwt:*").Select(k => Mask((string)k!)).Order(StringComparer.Ordinal).ToList();
        var evidence = new JsonObject
        {
            ["laravelRef"] = laravel.LaravelRef,
            ["recordedAtUtc"] = DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            ["export"] = JsonNode.Parse(export1.Stdout.Trim()),
            ["redisKeysDb1"] = new JsonArray(keys.Distinct().Select(k => (JsonNode)k).ToArray()),
            ["checks"] = checks,
            ["failures"] = failures,
        };
        var path = Path.Combine(repo, "tests", "Ewan.ContractTests", "Identity", "revocation-protocol.evidence.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, evidence.ToJsonString(new JsonSerializerOptions(JsonSerializerOptions.Default) { WriteIndented = true, NewLine = "\n" }) + "\n", ct).ConfigureAwait(false);
        Console.WriteLine($"{checks.Count - failures}/{checks.Count} checks passed → {Path.GetRelativePath(repo, path)}");
        return failures == 0 ? 0 : 1;
    }

    private static async Task<string> LoginAsync(LaravelTarget laravel, string repo, CancellationToken ct)
    {
        var scenario = GoldenFiles.ReadScenario(Path.Combine(repo, "tests", "Ewan.ContractTests", "Goldens", "S-026", "client-login", "login-phone-ok.scenario.json"));
        using var form = new MultipartFormDataContent();
        foreach (var field in scenario.Steps[0].Form!)
        {
            form.Add(new StringContent(field.Value), field.Name);
        }

        using var request = Request(HttpMethod.Post, "api/client/login", null);
        request.Content = form;
        using var response = await laravel.Http.SendAsync(request, ct).ConfigureAwait(false);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false))!;
        return (string?)body["data"]?["token"] ?? throw new InvalidOperationException($"login failed: {(int)response.StatusCode}");
    }

    private static async Task<int> StatusAsync(LaravelTarget laravel, string token, CancellationToken ct)
    {
        using var request = Request(HttpMethod.Get, AuthRoute, token);
        using var response = await laravel.Http.SendAsync(request, ct).ConfigureAwait(false);
        return (int)response.StatusCode;
    }

    private static async Task<int> LogoutAsync(LaravelTarget laravel, string token, CancellationToken ct)
    {
        using var request = Request(HttpMethod.Post, "api/client/logout", token);
        using var response = await laravel.Http.SendAsync(request, ct).ConfigureAwait(false);
        return (int)response.StatusCode;
    }

    private static HttpRequestMessage Request(HttpMethod method, string path, string? token)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Host = RecordingEnvironment.Host;
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return request;
    }

    private static string Jti(string token) =>
        LaravelJwt.Decode(token, RecordingEnvironment.JwtSecret, DateTimeOffset.UtcNow).Jti ?? throw new InvalidOperationException("token without jti");

    /// <summary>Key names with the jti / hash replaced, so the evidence shows the physical layout, not token ids.</summary>
    private static string Mask(string key) =>
        key.Contains("ewan:jwt:revoked:", StringComparison.Ordinal) ? key[..(key.IndexOf("ewan:jwt:revoked:", StringComparison.Ordinal) + 17)] + "{jti}" : key;
}
