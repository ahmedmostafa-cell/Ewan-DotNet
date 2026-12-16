using Ewan.Application.Identity;
using Ewan.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using StackExchange.Redis;

namespace Ewan.API.Hosting;

/// <summary>
/// R-05: one-shot commands of the API image, run as <c>dotnet Ewan.API.dll &lt;command&gt;</c> instead of the web host.
/// <c>migrate</c> checks the deployment settings and applies pending EF migrations (the container entrypoint runs it
/// before Kestrel, so a deploy with bad settings or an unreachable database fails instead of serving); <c>ready</c> is the
/// container health check: settings, database reachable with no pending migration, Redis answers. Neither seeds anything.
/// <c>import-storage</c> (G-09) is run by <see cref="StorageImport"/>.
/// </summary>
public static class HostCommands
{
    public const string Migrate = "migrate";
    public const string Ready = "ready";

    /// <summary>G-09: unpack an uploads archive into the public disk (<see cref="StorageImport"/>).</summary>
    public const string ImportStorage = "import-storage";

    /// <summary>The command named by the first argument, or null to run the web host.</summary>
    public static string? Parse(string[] args) =>
        args is [var first, ..] && first is Migrate or Ready or ImportStorage ? first : null;

    /// <summary>Problems that make a deployment unusable (empty when the settings are complete).</summary>
    public static IReadOnlyList<string> SettingProblems(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var problems = new List<string>();
        void Require(string key, string why)
        {
            if (string.IsNullOrWhiteSpace(configuration[key]))
            {
                problems.Add($"{key} is not set ({why}).");
            }
        }

        Require("ConnectionStrings:Ewan", "the database");
        Require("ConnectionStrings:Redis", "token revocation and rate limits");
        var laravel = LaravelIdentityOptions.Section + ":";
        var secret = configuration[laravel + "JwtSecret"] ?? "";
        if (secret.Length < 32)
        {
            problems.Add($"{laravel}JwtSecret must be at least 32 characters (signs every app token).");
        }

        Require(laravel + "StorageRoot", "uploaded images");
        var driver = configuration[laravel + "FilesystemDriver"] ?? "local";
        if (driver is not ("local" or "public"))
        {
            problems.Add($"{laravel}FilesystemDriver must be 'local' or 'public' (is '{driver}').");
        }
        else if (driver == "public")
        {
            Require(laravel + "AppUrl", "absolute image URLs on the public disk");
        }

        return problems;
    }

    /// <summary>Settings that are optional but switch a feature off (printed, never fatal).</summary>
    public static IReadOnlyList<string> SettingWarnings(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var laravel = LaravelIdentityOptions.Section + ":";
        var warnings = new List<string>();
        if (string.IsNullOrWhiteSpace(configuration[laravel + "FirebaseCredentials"]))
        {
            warnings.Add($"{laravel}FirebaseCredentials is empty: push notifications are not sent.");
        }

        if (string.IsNullOrWhiteSpace(configuration[laravel + "SmsToken"]))
        {
            warnings.Add($"{laravel}SmsToken is empty: SMS sending fails unless SMS is switched off in settings.");
        }

        return warnings;
    }

    /// <summary>Runs <paramref name="command"/>; the process exit code (0 = success).</summary>
    public static async Task<int> RunAsync(string command, IServiceProvider services, IConfiguration configuration, TextWriter output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(output);
        if (command is not (Migrate or Ready))
        {
            await output.WriteLineAsync($"Unknown command '{command}'. Use '{Migrate}' or '{Ready}'.").ConfigureAwait(false);
            return 2;
        }

        var problems = SettingProblems(configuration);
        if (problems.Count > 0)
        {
            foreach (var problem in problems)
            {
                await output.WriteLineAsync("Refused: " + problem).ConfigureAwait(false);
            }

            return 1;
        }

        try
        {
            await using var scope = services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            return command == Migrate
                ? await MigrateAsync(db, configuration, output, cancellationToken).ConfigureAwait(false)
                : await ReadyAsync(db, scope.ServiceProvider.GetRequiredService<IConnectionMultiplexer>(), output, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            await output.WriteLineAsync($"Failed: {e.GetType().Name}: {e.Message}").ConfigureAwait(false);
            return 1;
        }
    }

    private static async Task<int> MigrateAsync(AppDbContext db, IConfiguration configuration, TextWriter output, CancellationToken cancellationToken)
    {
        foreach (var warning in SettingWarnings(configuration))
        {
            await output.WriteLineAsync("Warning: " + warning).ConfigureAwait(false);
        }

        var pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken).ConfigureAwait(false)).ToList();
        await db.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
        await output.WriteLineAsync(pending.Count == 0
            ? "Schema up to date."
            : $"Applied {pending.Count} migration(s): {string.Join(", ", pending)}").ConfigureAwait(false);
        return 0;
    }

    private static async Task<int> ReadyAsync(AppDbContext db, IConnectionMultiplexer redis, TextWriter output, CancellationToken cancellationToken)
    {
        if (!await db.Database.CanConnectAsync(cancellationToken).ConfigureAwait(false))
        {
            await output.WriteLineAsync("Not ready: the database does not answer.").ConfigureAwait(false);
            return 1;
        }

        var pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken).ConfigureAwait(false)).ToList();
        if (pending.Count > 0)
        {
            await output.WriteLineAsync($"Not ready: {pending.Count} pending migration(s).").ConfigureAwait(false);
            return 1;
        }

        await redis.GetDatabase().PingAsync().ConfigureAwait(false);
        await output.WriteLineAsync("Ready.").ConfigureAwait(false);
        return 0;
    }
}
