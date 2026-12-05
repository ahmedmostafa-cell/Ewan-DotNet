using Ewan.UnitTests.Infrastructure;

namespace Ewan.UnitTests.Architecture;

/// <summary>
/// R-04 FR-007 (rev 4: one deployment, no coexistence): the legacy-schema mapping, the strangler gateway, the Laravel
/// patch folder and the statement-parity write primitives stay retired.
/// </summary>
[Trait("Category", "R04")]
public sealed class CoexistenceFenceTests
{
    private static readonly string[] RetiredTypeNames = ["EwanDbContext", "IEwanConnectionFactory", "ILaravelWrites", "LaravelSessionInterceptor"];

    [Fact]
    public void No_retired_namespace_or_type_is_compiled()
    {
        var types = new[]
        {
            typeof(Ewan.Domain.DependencyInjection).Assembly,
            typeof(Ewan.Application.DependencyInjection).Assembly,
            typeof(Ewan.Infrastructure.DependencyInjection).Assembly,
            typeof(Ewan.API.DependencyInjection).Assembly,
        }.SelectMany(a => a.GetTypes()).ToList();

        types.Where(t => t.Namespace is "Ewan.Domain.Entities" or "Ewan.Infrastructure.Persistence" || (t.Namespace ?? "").StartsWith("Ewan.Infrastructure.Persistence.", StringComparison.Ordinal))
            .Should().BeEmpty("the legacy Laravel schema mapping is retired; the model is Ewan.Domain.Model");
        types.Where(t => RetiredTypeNames.Contains(t.Name)).Should().BeEmpty();
    }

    [Fact]
    public void Gateway_project_and_laravel_patch_folder_are_gone()
    {
        Directory.Exists(Path.Combine(RepoPaths.Src, "Ewan.Gateway")).Should().BeFalse();
        Directory.Exists(Path.Combine(RepoPaths.Root, "laravel-compat")).Should().BeFalse();
        File.ReadAllText(Path.Combine(RepoPaths.Root, "Ewan.sln")).Should().NotContain("Ewan.Gateway");
    }
}
