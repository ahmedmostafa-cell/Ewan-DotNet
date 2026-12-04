using System.Data.Common;
using Ewan.API;
using Ewan.Golden;
using Ewan.Golden.Model;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using MySqlConnector;
using StackExchange.Redis;
using Testcontainers.MySql;
using Testcontainers.Redis;

namespace Ewan.ContractTests.Replay;

/// <summary>
/// The .NET side of a replay (spec S-003 FR-007): the API hosted in-process against disposable MySQL (schema of record
/// + the scenario's seed) and Redis, with the same fixed values the recorder gave Laravel.
/// </summary>
public sealed class DotNetTarget : IScenarioTarget, IAsyncLifetime
{
    private readonly MySqlContainer _mysql = new MySqlBuilder(RecordingEnvironment.MySqlImage)
        .WithCommand("--default-authentication-plugin=mysql_native_password")
        .WithUsername("root")
        .WithDatabase("ewan")
        .Build();

    private readonly RedisContainer _redis = new RedisBuilder(RecordingEnvironment.RedisImage).Build();
    private WebApplicationFactory<ApiAssemblyMarker> _factory = null!;
    private string _schema = null!;

    public HttpClient Http { get; private set; } = null!;

    public IConnectionMultiplexer Redis { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_mysql.StartAsync(), _redis.StartAsync()).ConfigureAwait(false);
        _schema = await File.ReadAllTextAsync(Paths.Repo("db", "schema", "ewan-schema.provisional.sql")).ConfigureAwait(false);
        Redis = await ConnectionMultiplexer.ConnectAsync(_redis.GetConnectionString() + ",allowAdmin=true").ConfigureAwait(false);
        _factory = new WebApplicationFactory<ApiAssemblyMarker>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Ewan", _mysql.GetConnectionString());
            builder.UseSetting("ConnectionStrings:Redis", _redis.GetConnectionString());
            builder.UseSetting("App:Url", RecordingEnvironment.AppUrl);
            builder.UseSetting("Jwt:Secret", RecordingEnvironment.JwtSecret);
        });
        Http = _factory.CreateClient();
    }

    public async Task<DbConnection> OpenDatabaseAsync(CancellationToken cancellationToken)
    {
        var connection = new MySqlConnection(HarnessConnection.Options(_mysql.GetConnectionString()));
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        return connection;
    }

    public async Task ResetAsync(string seedSql, CancellationToken cancellationToken)
    {
        var admin = new MySqlConnectionStringBuilder(_mysql.GetConnectionString()) { Database = "", AllowUserVariables = true };
        await using (var connection = new MySqlConnection(admin.ConnectionString))
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var command = connection.CreateCommand();
            command.CommandText = "DROP DATABASE IF EXISTS ewan; CREATE DATABASE ewan; USE ewan;\n" + _schema + "\n" + seedSql;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        MySqlConnection.ClearAllPools();
        await Redis.GetServers()[0].FlushAllDatabasesAsync().ConfigureAwait(false);
    }

    /// <summary>.NET has no outgoing integrations yet; S-012 adds capture of push/SMS here.</summary>
    public Task<IReadOnlyList<SideEffect>> DrainSideEffectsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SideEffect>>([]);

    public async ValueTask DisposeAsync()
    {
        Http?.Dispose();
        Redis?.Dispose();
        if (_factory is not null)
        {
            await _factory.DisposeAsync().ConfigureAwait(false);
        }

        await _mysql.DisposeAsync().ConfigureAwait(false);
        await _redis.DisposeAsync().ConfigureAwait(false);
    }
}
