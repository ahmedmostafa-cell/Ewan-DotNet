using Ewan.Infrastructure.Seeding;

namespace Ewan.UnitTests.Seeding;

/// <summary>R-02 FR-002: the seeder can never wipe or fill the wrong database.</summary>
[Trait("Category", "R02")]
public sealed class SeedGuardTests
{
    [Theory]
    [InlineData("Production")]
    [InlineData("production")]
    public void Production_is_refused_for_every_command(string environment)
    {
        SeedGuard.Refusal("reset", yes: true, environment).Should().Contain("Production");
        SeedGuard.Refusal("seed", yes: true, environment).Should().Contain("Production");
    }

    [Fact]
    public void Reset_requires_explicit_confirmation()
    {
        SeedGuard.Refusal("reset", yes: false, "Development").Should().Contain("--yes");
        SeedGuard.Refusal("reset", yes: true, "Development").Should().BeNull();
        SeedGuard.Refusal("reset", yes: true, null).Should().BeNull();
    }

    [Fact]
    public void Seed_needs_no_confirmation_but_an_empty_database()
    {
        SeedGuard.Refusal("seed", yes: false, "Development").Should().BeNull();
        SeedGuard.RefuseNonEmpty(existingUsers: 0).Should().BeNull();
        SeedGuard.RefuseNonEmpty(existingUsers: 3).Should().Contain("not empty");
    }

    [Fact]
    public void Unknown_commands_are_refused()
    {
        SeedGuard.Refusal("drop", yes: true, "Development").Should().Contain("reset").And.Contain("seed");
    }
}
