namespace Ewan.IntegrationTests.Infrastructure;

/// <summary>Repository paths for test assets kept in the repo (schema of record, parity cases).</summary>
internal static class RepoRoot
{
    private static readonly Lazy<string> Root = new(() =>
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !System.IO.File.Exists(Path.Combine(dir.FullName, "Ewan.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Ewan.sln not found above " + AppContext.BaseDirectory);
    });

    public static string File(params string[] parts) => Path.Combine([Root.Value, .. parts]);
}
