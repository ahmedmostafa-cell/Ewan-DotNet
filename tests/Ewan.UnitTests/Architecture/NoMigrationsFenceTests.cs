using Ewan.Infrastructure.Data;
using Ewan.Infrastructure.Persistence;
using Ewan.UnitTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Ewan.UnitTests.Architecture;

/// <summary>
/// Constitution III (2.0.0, rev 4): migrations exist only for the new schema (<see cref="AppDbContext"/>) and only in
/// <c>src/Ewan.Infrastructure/Data/Migrations</c>; the legacy Laravel-schema context stays migration-free.
/// </summary>
[Trait("Category", "S001")]
[Trait("Category", "R01")]
public sealed class NoMigrationsFenceTests
{
    [Fact]
    public void The_only_migrations_folder_is_the_new_schema_folder()
    {
        Directory.GetDirectories(RepoPaths.Src, "Migrations", SearchOption.AllDirectories)
            .Select(d => Path.GetRelativePath(RepoPaths.Src, d).Replace(Path.DirectorySeparatorChar, '/'))
            .Should().Equal("Ewan.Infrastructure/Data/Migrations");
    }

    [Fact]
    public void Every_migration_belongs_to_the_new_schema_and_none_to_the_legacy_context()
    {
        var assemblies = new[]
        {
            typeof(Ewan.Domain.DependencyInjection).Assembly,
            typeof(Ewan.Application.DependencyInjection).Assembly,
            typeof(Ewan.Infrastructure.DependencyInjection).Assembly,
            typeof(Ewan.API.DependencyInjection).Assembly,
        };

        var migrations = assemblies.SelectMany(a => a.GetTypes())
            .Where(t => typeof(Migration).IsAssignableFrom(t) || typeof(ModelSnapshot).IsAssignableFrom(t))
            .ToList();

        migrations.Should().NotBeEmpty();
        migrations.Should().AllSatisfy(t =>
        {
            t.Namespace.Should().Be("Ewan.Infrastructure.Data.Migrations");
            t.GetCustomAttributes(typeof(DbContextAttribute), false).Cast<DbContextAttribute>()
                .Should().ContainSingle().Which.ContextType.Should().Be<AppDbContext>().And.NotBe<EwanDbContext>();
        });
    }
}
