using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Ewan.API;
using Ewan.Application.Identity;
using Ewan.Application.RateLimiting;
using Ewan.Application.SideEffects;
using Ewan.Infrastructure.Data;
using Ewan.Infrastructure.Seeding;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ewan.IntegrationTests.Auth;

/// <summary>The API on a seeded new schema with a recording (optionally failing) SMS sender and real in-memory revocations.</summary>
public sealed class ClientAuthFixture : IAsyncLifetime
{
    public const string Secret = "client-auth-test-jwt-secret-0123456789abcdef";

    private readonly MySqlContainerFixture _mysql = new();

    public WebApplicationFactory<ApiAssemblyMarker> Factory { get; private set; } = null!;

    public FakeSms Sms { get; } = new();

    public string StorageRoot { get; } = Directory.CreateTempSubdirectory("ewan-auth-").FullName;

    public string ConnectionString => _mysql.ConnectionString;

    public AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>();
        AppDbContextFactory.Configure(options, _mysql.ConnectionString).AddInterceptors(new TimestampInterceptor(TimeProvider.System));
        return new AppDbContext(options.Options);
    }

    public async ValueTask InitializeAsync()
    {
        await _mysql.InitializeAsync();
        await SimulationSeeder.ResetAndSeedAsync(_mysql.ConnectionString, SeedOptions.For(SeedScale.Small, 42), TestContext.Current.CancellationToken);
        Factory = new WebApplicationFactory<ApiAssemblyMarker>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Ewan", _mysql.ConnectionString);
            builder.UseSetting("Laravel:JwtSecret", Secret);
            builder.UseSetting("Laravel:StorageRoot", StorageRoot);
            builder.UseSetting("Laravel:FilesystemDriver", "public");
            builder.UseSetting("Laravel:AppUrl", "http://ewan.test");
            builder.ConfigureTestServices(services => services
                .AddSingleton<IRateLimitStore, NoLimits>()
                .AddSingleton<IRevocationStore, MemoryRevocations>()
                .AddSingleton<ISmsSender>(Sms));
        });
    }

    public async ValueTask DisposeAsync()
    {
        await Factory.DisposeAsync();
        await _mysql.DisposeAsync();
        Directory.Delete(StorageRoot, recursive: true);
    }

    /// <summary>A JSON POST as the app sends it (host ewan.test, Accept-Language, optional bearer).</summary>
    public Task<(HttpStatusCode Status, JsonNode Body)> PostAsync(string path, JsonNode? json = null, string? token = null, string locale = "en") =>
        SendAsync(HttpMethod.Post, path, json, token, locale);

    /// <summary>Any verb with a JSON body (empty object when none).</summary>
    public async Task<(HttpStatusCode Status, JsonNode Body)> SendAsync(HttpMethod method, string path, JsonNode? json = null, string? token = null, string locale = "en")
    {
        using var client = Factory.CreateClient();
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Host = "ewan.test";
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.AcceptLanguage.ParseAdd(locale);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        request.Content = new StringContent((json ?? new JsonObject()).ToJsonString(), Encoding.UTF8, "application/json");
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        return (response.StatusCode, JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!);
    }

    /// <summary>A multipart POST with a PNG under <paramref name="pngField"/>.</summary>
    public async Task<(HttpStatusCode Status, JsonNode Body)> PostFormAsync(string path, IEnumerable<(string Name, string Value)> fields, string pngField, string? token = null)
    {
        using var client = Factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Host = "ewan.test";
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        var form = new MultipartFormDataContent();
        foreach (var (name, value) in fields)
        {
            form.Add(new StringContent(value, Encoding.UTF8), name);
        }

        var file = new ByteArrayContent(Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg=="));
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(file, pngField, "avatar.png");
        request.Content = form;
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        return (response.StatusCode, JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!);
    }

    /// <summary>Runs raw SQL on the test database (settings toggles, failure triggers).</summary>
    public async Task SqlAsync(string sql)
    {
        await using var db = CreateContext();
        await db.Database.ExecuteSqlRawAsync(sql, TestContext.Current.CancellationToken);
    }

    /// <summary>Sets (or, with null, removes) a <c>settings</c> row; the seed has neither SMS nor verification-type rows.</summary>
    public async Task SettingAsync(string key, string? value)
    {
        await using var db = CreateContext();
        await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM settings WHERE `key` = {key}", TestContext.Current.CancellationToken);
        if (value is not null)
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO settings (`key`, `value`, `type`, created_at, updated_at) VALUES ({key}, {value}, 'string', UTC_TIMESTAMP(), UTC_TIMESTAMP())",
                TestContext.Current.CancellationToken);
        }
    }

    public sealed class FakeSms : ISmsSender
    {
        public ConcurrentQueue<(string Mobile, string Message)> Sent { get; } = new();

        /// <summary>Phones whose SMS fails as OurSMS does on a non-2xx answer.</summary>
        public ConcurrentDictionary<string, bool> Failing { get; } = new();

        public Task<(bool Success, string Message)> SendAsync(string mobile, string message, CancellationToken cancellationToken)
        {
            if (Failing.ContainsKey(mobile))
            {
                throw new HttpRequestException("OurSMS answered 500");
            }

            Sent.Enqueue((mobile, message));
            return Task.FromResult((true, "SMS sent successfully."));
        }
    }

    private sealed class NoLimits : IRateLimitStore
    {
        public Task<long> AttemptsAsync(string key, CancellationToken cancellationToken) => Task.FromResult(0L);

        public Task<bool> TooManyAttemptsAsync(string key, int maxAttempts, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task<long> HitAsync(string key, int decaySeconds, CancellationToken cancellationToken) => Task.FromResult(1L);
    }

    private sealed class MemoryRevocations : IRevocationStore
    {
        private readonly ConcurrentDictionary<string, bool> _revoked = new();

        public Task<bool> IsRevokedAsync(string jti, CancellationToken cancellationToken) => Task.FromResult(_revoked.ContainsKey(jti));

        public Task RevokeAsync(string jti, DateTimeOffset? until, CancellationToken cancellationToken)
        {
            _revoked[jti] = true;
            return Task.CompletedTask;
        }
    }
}
