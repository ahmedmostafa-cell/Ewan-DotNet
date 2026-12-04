using DotNet.Testcontainers.Builders;

namespace Ewan.IntegrationTests.Infrastructure;

/// <summary>Spec FR-019: container tests fail loudly when Docker is missing — they are never skipped.</summary>
internal static class DockerRequirement
{
    public const string Message = "Docker is required for integration tests (design D17). Start Docker Desktop.";

    public static async Task StartAsync(Func<Task> start)
    {
        try
        {
            await start().ConfigureAwait(false);
        }
        catch (Exception ex) when (IsDockerUnavailable(ex))
        {
            throw new InvalidOperationException(Message, ex);
        }
    }

    internal static bool IsDockerUnavailable(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
        {
            // Primary signal: Testcontainers' own exception when no Docker endpoint is reachable.
            if (e is DockerUnavailableException)
            {
                return true;
            }

            // Fallbacks for failures raised below Testcontainers (Docker client / transport), identified by
            // the messages they carry on this platform:
            // - Testcontainers' wording when the engine is down or misconfigured;
            // - the Windows named pipes Docker Desktop listens on (docker_engine, dockerDesktopLinuxEngine).
            if (e.Message.Contains("Docker is either not running", StringComparison.OrdinalIgnoreCase)
                || e.Message.Contains("docker_engine", StringComparison.OrdinalIgnoreCase)
                || e.Message.Contains("dockerDesktopLinuxEngine", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
