namespace Ewan.ContractTests.Replay;

internal static class Paths
{
    private static readonly Lazy<string> Root = new(() =>
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Ewan.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Ewan.sln not found");
    });

    public static string Repo(params string[] parts) => Path.Combine([Root.Value, .. parts]);

    public static string Contract(params string[] parts) => Repo(["tests", "Ewan.ContractTests", .. parts]);
}
