using System.Xml.Linq;
using Ewan.UnitTests.Infrastructure;

namespace Ewan.UnitTests.Architecture;

/// <summary>Spec FR-006/FR-007, design D22: central versions only; banned libraries never appear.</summary>
[Trait("Category", "S001")]
public sealed class PackageFenceTests
{
    [Fact]
    public void Banned_packages_are_not_in_the_central_list()
    {
        var versions = XDocument.Load(RepoPaths.PackagesProps)
            .Descendants("PackageVersion")
            .Select(e => (Id: e.Attribute("Include")!.Value, Version: e.Attribute("Version")!.Value))
            .ToList();

        versions.Should().NotContain(p => p.Id.StartsWith("MediatR", StringComparison.OrdinalIgnoreCase));
        versions.Should().NotContain(p => p.Id.StartsWith("AutoMapper", StringComparison.OrdinalIgnoreCase));
        versions.Should().NotContain(
            p => p.Id.Equals("FluentAssertions", StringComparison.OrdinalIgnoreCase)
                 && int.Parse(p.Version.Split('.')[0], System.Globalization.CultureInfo.InvariantCulture) >= 8);
    }

    [Fact]
    public void No_project_pins_a_package_version()
    {
        var offenders = Directory.GetFiles(RepoPaths.Root, "*.csproj", SearchOption.AllDirectories)
            .Where(p => !p.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            .SelectMany(p => XDocument.Load(p).Descendants("PackageReference")
                .Where(e => e.Attribute("Version") is not null || e.Attribute("VersionOverride") is not null)
                .Select(e => $"{Path.GetFileName(p)}: {e.Attribute("Include")?.Value}"))
            .ToList();

        offenders.Should().BeEmpty("versions are centrally managed in Directory.Packages.props");
    }
}
