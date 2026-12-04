namespace Ewan.UnitTests.Infrastructure;

/// <summary>Locates the repository root (the folder holding <c>Ewan.sln</c>) from the test output folder.</summary>
internal static class RepoPaths
{
    private static readonly Lazy<string> RootLazy = new(FindRoot);

    public static string Root => RootLazy.Value;

    public static string Src => Path.Combine(Root, "src");

    public static string PackagesProps => Path.Combine(Root, "Directory.Packages.props");

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Ewan.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Ewan.sln not found above " + AppContext.BaseDirectory);
    }
}
