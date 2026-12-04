using Ewan.UnitTests.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Ewan.UnitTests.Architecture;

/// <summary>Constitution III / design D3: no EF migrations, ever.</summary>
[Trait("Category", "S001")]
public sealed class NoMigrationsFenceTests
{
    [Fact]
    public void No_migrations_folder_exists_under_src()
    {
        Directory.GetDirectories(RepoPaths.Src, "Migrations", SearchOption.AllDirectories)
            .Should().BeEmpty();
    }

    [Fact]
    public void No_production_type_derives_from_Migration()
    {
        var assemblies = new[]
        {
            typeof(Ewan.Domain.DependencyInjection).Assembly,
            typeof(Ewan.Application.DependencyInjection).Assembly,
            typeof(Ewan.Infrastructure.DependencyInjection).Assembly,
            typeof(Ewan.API.DependencyInjection).Assembly,
        };

        assemblies.SelectMany(a => a.GetTypes())
            .Where(t => typeof(Migration).IsAssignableFrom(t))
            .Should().BeEmpty();
    }
}
