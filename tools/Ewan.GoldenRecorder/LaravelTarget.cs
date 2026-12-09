using System.Data.Common;
using System.Formats.Tar;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Images;
using DotNet.Testcontainers.Networks;
using Ewan.Golden;
using Ewan.Golden.Json;
using Ewan.Golden.Model;
using MySqlConnector;
using StackExchange.Redis;
using Testcontainers.MySql;
using Testcontainers.Redis;

namespace Ewan.GoldenRecorder;

/// <summary>
/// The exact production Laravel (image built by its own <c>Dockerfile</c> from <c>git archive</c>) on a private Docker
/// network with MySQL, Redis and a capture service standing in for FCM/OAuth/OurSMS (spec S-003 FR-003).
/// Nothing leaves the machine; no real credential is used.
/// </summary>
internal sealed class LaravelTarget : IScenarioTarget, IAsyncDisposable
{
    private const int LaravelPort = 8080;
    private readonly string _schemaSql;
    private readonly string _seedsDirectory;
    private INetwork _network = null!;
    private MySqlContainer _mysql = null!;
    private RedisContainer _redis = null!;
    private IContainer _capture = null!;
    private IContainer _laravel = null!;
    private int _captureLinesSeen;
    private string _context = "";
    private string _imageTag = "";

    private LaravelTarget(string schemaSql, string seedsDirectory)
    {
        _schemaSql = schemaSql;
        _seedsDirectory = seedsDirectory;
    }

    public HttpClient Http { get; private set; } = null!;

    public IConnectionMultiplexer Redis { get; private set; } = null!;

    public string LaravelRef { get; private set; } = "";

    public string MySqlVersion { get; private set; } = "";

    public static async Task<LaravelTarget> StartAsync(string laravelPath, string gitRef, string schemaSql, string seedsDirectory, CancellationToken ct)
    {
        var target = new LaravelTarget(schemaSql, seedsDirectory);
        await target.InitializeAsync(laravelPath, gitRef, ct).ConfigureAwait(false);
        return target;
    }

    private async Task InitializeAsync(string laravelPath, string gitRef, CancellationToken ct)
    {
        var sha = (await Git(laravelPath, $"rev-parse {gitRef}").ConfigureAwait(false)).Trim();
        LaravelRef = $"{gitRef}@{sha}";
        var context = Path.Combine(Path.GetTempPath(), "ewan-golden-laravel-" + sha[..12]);
        if (!Directory.Exists(context))
        {
            var tar = context + ".tar";
            await Git(laravelPath, $"archive --format=tar -o \"{tar}\" {sha}").ConfigureAwait(false);
            Directory.CreateDirectory(context);
            await TarFile.ExtractToDirectoryAsync(tar, context, overwriteFiles: true, ct).ConfigureAwait(false);
            File.Delete(tar);
        }

        _context = context;
        _imageTag = $"ewan-laravel-golden:{sha[..12]}";
        var image = await BuildImageAsync(context, _imageTag, ct).ConfigureAwait(false);

        _network = new NetworkBuilder().Build();
        await _network.CreateAsync(ct).ConfigureAwait(false);

        _mysql = new MySqlBuilder(RecordingEnvironment.MySqlImage)
            .WithCommand("--default-authentication-plugin=mysql_native_password")
            .WithUsername("root")
            .WithDatabase("ewan")
            .WithNetwork(_network).WithNetworkAliases("mysql")
            .Build();
        _redis = new RedisBuilder(RecordingEnvironment.RedisImage).WithNetwork(_network).WithNetworkAliases("redis").Build();
        _capture = new ContainerBuilder(RecordingEnvironment.CaptureImage)
            .WithNetwork(_network).WithNetworkAliases(RecordingEnvironment.CapturedHosts)
            .WithEnvironment("HTTP_PORT", "80").WithEnvironment("HTTPS_PORT", "443").WithEnvironment("LOG_WITHOUT_NEWLINE", "true")
            .Build();
        await Task.WhenAll(_mysql.StartAsync(ct), _redis.StartAsync(ct), _capture.StartAsync(ct)).ConfigureAwait(false);

        await StartLaravelAsync(image, new Dictionary<string, string>(), ct).ConfigureAwait(false);
        Redis = await ConnectionMultiplexer.ConnectAsync(_redis.GetConnectionString() + ",allowAdmin=true").ConfigureAwait(false);

        await using var connection = await OpenDatabaseAsync(ct).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT @@version";
        MySqlVersion = (string)(await command.ExecuteScalarAsync(ct).ConfigureAwait(false))!;
    }

    /// <summary>
    /// Container replacement (storage protocol): stops the running Laravel container and starts one built from the
    /// same source with <paramref name="patch"/> applied to a copy of the build context (Laravel's own Dockerfile,
    /// so the autoloader sees new classes), on the same network, MySQL and Redis.
    /// </summary>
    public async Task ReplaceLaravelAsync(string patchName, Action<string> patch, IReadOnlyDictionary<string, string> environment, CancellationToken ct, string? storageBindMount = null)
    {
        ArgumentNullException.ThrowIfNull(patch);
        var patched = _context + "-" + patchName;
        if (Directory.Exists(patched))
        {
            Directory.Delete(patched, recursive: true);
        }

        CopyDirectory(_context, patched);
        patch(patched);
        var image = await BuildImageAsync(patched, _imageTag + "-" + patchName, ct).ConfigureAwait(false);
        await _laravel.StopAsync(ct).ConfigureAwait(false);
        await _laravel.DisposeAsync().ConfigureAwait(false);
        Http.Dispose();
        await StartLaravelAsync(image, environment, ct, storageBindMount).ConfigureAwait(false);
    }

    public Task<ExecResult> ExecAsync(IList<string> command, CancellationToken ct) => _laravel.ExecAsync(command, ct);

    public Task CopyAsync(byte[] content, string path, CancellationToken ct) => _laravel.CopyAsync(content, path, ct: ct);

    public string RedisConnectionString => _redis.GetConnectionString();

    private static async Task<IFutureDockerImage> BuildImageAsync(string context, string tag, CancellationToken ct)
    {
        Console.WriteLine($"building Laravel image {tag} …");
        var image = new ImageFromDockerfileBuilder()
            .WithDockerfileDirectory(context)
            .WithDockerfile("Dockerfile")
            .WithName(tag)
            .WithCleanUp(false)
            .Build();
        await image.CreateAsync(ct).ConfigureAwait(false);
        return image;
    }

    private async Task StartLaravelAsync(IImage image, IReadOnlyDictionary<string, string> overrides, CancellationToken ct, string? storageBindMount = null)
    {
        var dbPassword = new MySqlConnectionStringBuilder(_mysql.GetConnectionString()).Password;
        var environment = new Dictionary<string, string>
        {
            ["PORT"] = LaravelPort.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["APP_ENV"] = "production",
            ["APP_DEBUG"] = "false",
            ["APP_URL"] = RecordingEnvironment.AppUrl,
            ["APP_KEY"] = RecordingEnvironment.LaravelAppKey,
            ["JWT_SECRET"] = RecordingEnvironment.JwtSecret,
            ["DB_CONNECTION"] = "mysql",
            ["DB_HOST"] = "mysql",
            ["DB_PORT"] = "3306",
            ["DB_DATABASE"] = "ewan",
            ["DB_USERNAME"] = "root",
            ["DB_PASSWORD"] = dbPassword,
            ["REDIS_HOST"] = "redis",
            ["CACHE_DRIVER"] = "file",
            ["QUEUE_CONNECTION"] = "sync",
            ["LOG_CHANNEL"] = "stderr",
            ["FIREBASE_CREDENTIALS"] = SideEffectCapture.FakeFirebaseCredentials(),
            // OurSMS over plain HTTP to the capture (Guzzle verifies TLS; production uses https). Test-only token.
            ["SMS_API_URL"] = RecordingEnvironment.SmsApiUrl,
            ["SMS_TOKEN"] = RecordingEnvironment.SmsToken,
        };
        foreach (var (name, value) in overrides)
        {
            environment[name] = value;
        }

        var builder = new ContainerBuilder(image);
        if (storageBindMount is not null)
        {
            // The shared upload volume (design D25): Laravel's storage/app is a directory .NET also writes.
            builder = builder.WithBindMount(storageBindMount, "/var/www/html/storage/app");
        }

        _laravel = builder
            .WithNetwork(_network)
            .WithPortBinding(LaravelPort, true)
            .WithEnvironment(environment)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPort(LaravelPort).ForPath("/health")))
            .Build();
        await _laravel.StartAsync(ct).ConfigureAwait(false);
        // Redirects are recorded as answered (status + Location), not followed (S-054's web routes redirect to APP_URL).
#pragma warning disable CA2000 // the handler is owned and disposed by the client
        Http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = new Uri($"http://localhost:{_laravel.GetMappedPublicPort(LaravelPort)}/") };
#pragma warning restore CA2000
    }

    private static void CopyDirectory(string source, string destination)
    {
        foreach (var directory in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(directory.Replace(source, destination, StringComparison.Ordinal));
        }

        Directory.CreateDirectory(destination);
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            File.Copy(file, file.Replace(source, destination, StringComparison.Ordinal), overwrite: true);
        }
    }

    private async Task<DbConnection> OpenDatabaseAsync(CancellationToken cancellationToken)
    {
        var connection = new MySqlConnection(_mysql.GetConnectionString());
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        return connection;
    }

    /// <summary>Recreates Laravel's database: the legacy provisional schema plus the named SQL seed (Laravel recording inputs).</summary>
    public async Task ResetAsync(string seed, CancellationToken cancellationToken)
    {
        var seedSql = SeedLoader.Read(_seedsDirectory, seed);
        var admin = new MySqlConnectionStringBuilder(_mysql.GetConnectionString()) { Database = "", AllowUserVariables = true };
        await using (var connection = new MySqlConnection(admin.ConnectionString))
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var command = connection.CreateCommand();
            command.CommandText = "DROP DATABASE IF EXISTS ewan; CREATE DATABASE ewan; USE ewan;\n" + _schemaSql + "\n" + seedSql;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await Redis.GetServers()[0].FlushAllDatabasesAsync().ConfigureAwait(false);
        await _laravel.ExecAsync(["php", "artisan", "cache:clear"], cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<SideEffect>> DrainSideEffectsAsync(CancellationToken cancellationToken)
    {
        // The capture logs after answering: poll until the log stops growing so a step's calls land in that step.
        var lines = await CaptureLinesAsync(cancellationToken).ConfigureAwait(false);
        for (var i = 0; i < 10; i++)
        {
            await Task.Delay(200, cancellationToken).ConfigureAwait(false);
            var again = await CaptureLinesAsync(cancellationToken).ConfigureAwait(false);
            if (again.Count == lines.Count)
            {
                break;
            }

            lines = again;
        }

        if (Environment.GetEnvironmentVariable("EWAN_CAPTURE_DUMP") == "1")
        {
            var (raw, rawErr) = await _capture.GetLogsAsync(ct: cancellationToken).ConfigureAwait(false);
            Console.WriteLine("--- capture stdout ---");
            Console.WriteLine(raw);
            Console.WriteLine("--- capture stderr ---");
            Console.WriteLine(rawErr);
        }

        var fresh = lines.Skip(_captureLinesSeen).ToList();
        _captureLinesSeen = lines.Count;
        return fresh.Select(ParseCapture).ToList();
    }

    private async Task<List<string>> CaptureLinesAsync(CancellationToken cancellationToken)
    {
        var (stdout, _) = await _capture.GetLogsAsync(timestampsEnabled: false, ct: cancellationToken).ConfigureAwait(false);
        return stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(l => l.StartsWith('{')).ToList();
    }

    private static SideEffect ParseCapture(string line)
    {
        var entry = JsonNode.Parse(line)!;
        var bodyText = (string?)entry["body"] ?? "";
        var isJson = CanonicalJson.TryParse(bodyText, out var body);
        return new SideEffect(
            ((string?)entry["headers"]?["host"] ?? "").Split(':')[0],
            (string?)entry["method"] ?? "",
            (string?)entry["path"] ?? "",
            isJson ? body : null,
            isJson ? null : bodyText);
    }

    private static async Task<string> Git(string repo, string args)
    {
        using var git = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("git", $"-C \"{repo}\" {args}")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        var output = await git.StandardOutput.ReadToEndAsync().ConfigureAwait(false);
        await git.WaitForExitAsync().ConfigureAwait(false);
        return git.ExitCode == 0 ? output : throw new InvalidOperationException($"git {args}: {await git.StandardError.ReadToEndAsync().ConfigureAwait(false)}");
    }

    public async ValueTask DisposeAsync()
    {
        Http?.Dispose();
        Redis?.Dispose();
        foreach (var container in new IAsyncDisposable?[] { _laravel, _capture, _redis, _mysql })
        {
            if (container is not null)
            {
                await container.DisposeAsync().ConfigureAwait(false);
            }
        }

        if (_network is not null)
        {
            await _network.DeleteAsync().ConfigureAwait(false);
        }
    }
}
