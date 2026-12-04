using System.Data.Common;
using Ewan.API;
using Ewan.Golden;
using Ewan.Golden.Model;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using StackExchange.Redis;
using Testcontainers.Redis;

namespace Ewan.ContractTests.Replay;

/// <summary>
/// The .NET side of a replay (spec S-003 FR-007): the API hosted in-process against the run's shared MySQL (schema of
/// record + the scenario's seed, reset per scenario by Respawn, S-004) and a disposable Redis, with the same fixed values the recorder gave Laravel.
/// </summary>
public sealed class DotNetTarget : IScenarioTarget, IAsyncLifetime
{
    private readonly RedisContainer _redis = new RedisBuilder(RecordingEnvironment.RedisImage).Build();
    private readonly SideEffectCapture _capture = new();
    private WebApplicationFactory<ApiAssemblyMarker> _factory = null!;
    private string _connectionString = null!;

    public HttpClient Http { get; private set; } = null!;

    public IConnectionMultiplexer Redis { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        await _redis.StartAsync().ConfigureAwait(false);
        var schema = await File.ReadAllTextAsync(Paths.Repo("db", "schema", "ewan-schema.provisional.sql")).ConfigureAwait(false);
        _connectionString = await SharedMySql.ConnectionStringAsync(schema).ConfigureAwait(false);
        Redis = await ConnectionMultiplexer.ConnectAsync(_redis.GetConnectionString() + ",allowAdmin=true").ConfigureAwait(false);
        _factory = new WebApplicationFactory<ApiAssemblyMarker>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Ewan", _connectionString);
            builder.UseSetting("ConnectionStrings:Redis", _redis.GetConnectionString());
            // What the recorder gives Laravel (APP_NAME unset → Laravel's default Redis prefixes).
            builder.UseSetting("Laravel:AppUrl", RecordingEnvironment.AppUrl);
            builder.UseSetting("Laravel:JwtSecret", RecordingEnvironment.JwtSecret);
            builder.UseSetting("Laravel:RedisPrefix", "laravel_database_");
            builder.UseSetting("Laravel:CachePrefix", "laravel_cache");
            builder.UseSetting("Laravel:SmsApiUrl", RecordingEnvironment.SmsApiUrl);
            builder.UseSetting("Laravel:SmsToken", RecordingEnvironment.SmsToken);
            builder.UseSetting("Laravel:FirebaseCredentials", SideEffectCapture.FakeFirebaseCredentials());
            builder.ConfigureTestServices(services => services
                .AddHttpClient(Ewan.Infrastructure.SideEffects.LaravelServicesOptions.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(_capture.CreateHandler));
        });
        Http = _factory.CreateClient();
    }

    public async Task<DbConnection> OpenDatabaseAsync(CancellationToken cancellationToken)
    {
        var connection = new MySqlConnection(HarnessConnection.Options(_connectionString));
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        return connection;
    }

    public async Task ResetAsync(string seedSql, CancellationToken cancellationToken)
    {
        await SharedMySql.ResetAsync(_connectionString, seedSql).ConfigureAwait(false);
        await Redis.GetServers()[0].FlushAllDatabasesAsync().ConfigureAwait(false);
    }

    /// <summary>Push/SMS calls the API made since the last drain (S-012).</summary>
    public Task<IReadOnlyList<SideEffect>> DrainSideEffectsAsync(CancellationToken cancellationToken) =>
        Task.FromResult(_capture.Drain());

    /// <summary>The API's services (contract tests drive side-effect services directly).</summary>
    public IServiceProvider Services => _factory.Services;

    public async ValueTask DisposeAsync()
    {
        Http?.Dispose();
        Redis?.Dispose();
        if (_factory is not null)
        {
            await _factory.DisposeAsync().ConfigureAwait(false);
        }

        await _redis.DisposeAsync().ConfigureAwait(false);
    }
}
