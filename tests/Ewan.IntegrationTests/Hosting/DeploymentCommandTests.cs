using System.Net;
using Ewan.API;
using Ewan.API.Hosting;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.Redis;

namespace Ewan.IntegrationTests.Hosting;

/// <summary>R-05: the image's `migrate` and `ready` commands on a real empty MySQL and Redis, and the static files nginx used to serve.</summary>
[Trait("Category", "R05")]
public sealed class DeploymentCommandTests : IAsyncLifetime
{
    private const string Secret = "r05-deployment-test-jwt-secret-0123456789";
    private readonly MySqlContainerFixture _mysql = new();
    private readonly RedisContainer _redis = new RedisBuilder("redis:7-alpine").Build();
    private readonly string _storage = Directory.CreateTempSubdirectory("ewan-r05-").FullName;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _mysql.InitializeAsync();
        await DockerRequirement.StartAsync(() => _redis.StartAsync());
    }

    public async ValueTask DisposeAsync()
    {
        await _redis.DisposeAsync();
        await _mysql.DisposeAsync();
        Directory.Delete(_storage, recursive: true);
    }

    private WebApplicationFactory<ApiAssemblyMarker> Api(string? redis = null, string? secret = Secret) =>
        new WebApplicationFactory<ApiAssemblyMarker>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Ewan", _mysql.ConnectionString);
            builder.UseSetting("ConnectionStrings:Redis", redis ?? _redis.GetConnectionString());
            builder.UseSetting("Laravel:JwtSecret", secret);
            builder.UseSetting("Laravel:StorageRoot", _storage);
            builder.UseSetting("Laravel:FilesystemDriver", "public");
            builder.UseSetting("Laravel:AppUrl", "http://ewan.test");
        });

    private static async Task<(int Code, string Output)> RunAsync(WebApplicationFactory<ApiAssemblyMarker> api, string command)
    {
        var output = new StringWriter();
        var code = await HostCommands.RunAsync(command, api.Services, api.Services.GetRequiredService<IConfiguration>(), output, Ct);
        return (code, output.ToString());
    }

    [Fact]
    public async Task Migrate_applies_the_schema_once_and_ready_then_passes()
    {
        await using var api = Api();
        int all;
        using (var scope = api.Services.CreateScope())
        {
            all = scope.ServiceProvider.GetRequiredService<Ewan.Infrastructure.Data.AppDbContext>().Database.GetMigrations().Count();
        }

        var (code, output) = await RunAsync(api, HostCommands.Ready);
        (code, output.Trim()).Should().Be((1, $"Not ready: {all} pending migration(s)."), "an empty database is not ready");

        (code, output) = await RunAsync(api, HostCommands.Migrate);
        code.Should().Be(0, output);
        output.Should().Contain("Warning: Laravel:FirebaseCredentials is empty").And.Contain($"Applied {all} migration(s): ").And.Contain("InitialSchema");

        (code, output) = await RunAsync(api, HostCommands.Migrate);
        (code, output.Split('\n', StringSplitOptions.RemoveEmptyEntries)[^1].Trim()).Should().Be((0, "Schema up to date."), "migrate is idempotent");

        (code, output) = await RunAsync(api, HostCommands.Ready);
        (code, output.Trim()).Should().Be((0, "Ready."));

        await using var db = api.Services.CreateScope().ServiceProvider.GetRequiredService<Ewan.Infrastructure.Data.AppDbContext>();
        (await db.Users.CountAsync(Ct)).Should().Be(0, "migrate never seeds");
    }

    [Fact]
    public async Task Commands_refuse_bad_settings_and_report_unreachable_services()
    {
        await using (var weak = Api(secret: "short"))
        {
            var (code, output) = await RunAsync(weak, HostCommands.Migrate);
            (code, output.Trim()).Should().Be((1, "Refused: Laravel:JwtSecret must be at least 32 characters (signs every app token)."));
        }

        await using var noRedis = Api(redis: "127.0.0.1:1,connectTimeout=500,abortConnect=true");
        await RunAsync(noRedis, HostCommands.Migrate);
        var (failed, message) = await RunAsync(noRedis, HostCommands.Ready);
        (failed, message).Should().Match<(int Code, string Text)>(r => r.Code == 1 && r.Text.StartsWith("Failed: RedisConnectionException", StringComparison.Ordinal));

        var (unknown, text) = await RunAsync(noRedis, "seed");
        (unknown, text.Trim()).Should().Be((2, "Unknown command 'seed'. Use 'migrate' or 'ready'."));
    }

    [Fact]
    public async Task Uploaded_files_and_dashboard_assets_are_served_like_nginx_did()
    {
        await using var api = Api();
        var image = Path.Combine(_storage, "public", "images", "sliders", "r05.png");
        Directory.CreateDirectory(Path.GetDirectoryName(image)!);
        await File.WriteAllBytesAsync(image, [0x89, 0x50, 0x4E, 0x47], Ct);
        using var client = api.CreateClient();

        var upload = await client.GetAsync("/storage/images/sliders/r05.png", Ct);
        (upload.StatusCode, upload.Content.Headers.ContentType?.MediaType).Should().Be((HttpStatusCode.OK, "image/png"));
        (await upload.Content.ReadAsByteArrayAsync(Ct)).Should().Equal(0x89, 0x50, 0x4E, 0x47);

        var icon = await client.GetAsync("/dashboardAssets/order_icons/pending.png", Ct);
        icon.StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync("/dashboardAssets/images/icons/logo_sm.png", Ct)).StatusCode.Should().Be(HttpStatusCode.OK);

        var missing = await client.GetAsync("/storage/images/none.png", Ct);
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound, "an unknown file falls through to Laravel's 404");
    }
}
