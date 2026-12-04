using System.Xml.Linq;
using Ewan.UnitTests.Infrastructure;

namespace Ewan.UnitTests.Architecture;

/// <summary>Spec FR-002/FR-003, design D6: compiler-level layer rules, checked on declared and compiled references.</summary>
[Trait("Category", "S001")]
public sealed class ArchitectureFenceTests
{
    private static readonly Dictionary<string, string[]> Allowed = new(StringComparer.Ordinal)
    {
        ["Ewan.Domain"] = [],
        ["Ewan.Application"] = ["Ewan.Domain"],
        ["Ewan.Infrastructure"] = ["Ewan.Application"],
        ["Ewan.API"] = ["Ewan.Application", "Ewan.Infrastructure"],
        ["Ewan.Gateway"] = [],
    };

    // Transitive closure used for the compiled-assembly check.
    private static readonly Dictionary<string, string[]> AllowedCompiled = new(StringComparer.Ordinal)
    {
        ["Ewan.Domain"] = [],
        ["Ewan.Application"] = ["Ewan.Domain"],
        ["Ewan.Infrastructure"] = ["Ewan.Application", "Ewan.Domain"],
        ["Ewan.API"] = ["Ewan.Application", "Ewan.Infrastructure", "Ewan.Domain"],
        ["Ewan.Gateway"] = [],
    };

    [Fact]
    public void Every_production_project_is_a_known_layer()
    {
        var projects = Directory.GetFiles(RepoPaths.Src, "*.csproj", SearchOption.AllDirectories)
            .Select(Path.GetFileNameWithoutExtension)
            .ToList();

        projects.Should().BeEquivalentTo(Allowed.Keys, "every project under src/ must be classified into a layer (FR-003)");
    }

    [Theory]
    [InlineData("Ewan.Domain")]
    [InlineData("Ewan.Application")]
    [InlineData("Ewan.Infrastructure")]
    [InlineData("Ewan.API")]
    [InlineData("Ewan.Gateway")]
    public void Declared_project_references_follow_the_layer_rules(string project)
    {
        var csproj = Path.Combine(RepoPaths.Src, project, project + ".csproj");
        var declared = XDocument.Load(csproj)
            .Descendants("ProjectReference")
            .Select(e => Path.GetFileNameWithoutExtension(e.Attribute("Include")!.Value.Replace('\\', '/')))
            .ToList();

        declared.Should().BeEquivalentTo(Allowed[project], $"{project} may reference only {string.Join(", ", Allowed[project])}");
    }

    [Theory]
    [InlineData("Ewan.Domain", typeof(Ewan.Domain.DependencyInjection))]
    [InlineData("Ewan.Application", typeof(Ewan.Application.DependencyInjection))]
    [InlineData("Ewan.Infrastructure", typeof(Ewan.Infrastructure.DependencyInjection))]
    [InlineData("Ewan.API", typeof(Ewan.API.DependencyInjection))]
    public void Compiled_assemblies_reference_only_allowed_layers(string project, Type anchor)
    {
        var referenced = anchor.Assembly.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Where(n => n.StartsWith("Ewan.", StringComparison.Ordinal))
            .ToList();

        referenced.Should().OnlyContain(n => AllowedCompiled[project].Contains(n), $"{project} compiled against a forbidden layer");
    }

    [Fact]
    public void Gateway_assembly_references_no_ewan_layer()
    {
        typeof(Ewan.Gateway.GatewayAssemblyMarker).Assembly.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Should().NotContain(n => n.StartsWith("Ewan.", StringComparison.Ordinal));
    }
}
