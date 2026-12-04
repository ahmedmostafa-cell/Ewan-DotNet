using Ewan.Infrastructure.Persistence.Connection;
using Ewan.Infrastructure.Persistence.Session;
using Microsoft.Extensions.Configuration;
using MySqlConnector;

namespace Ewan.UnitTests.Persistence;

/// <summary>S-002 FR-003/FR-004: the D28 connection options are declared once and always applied.</summary>
[Trait("Category", "S002")]
public sealed class LaravelConnectionOptionsTests
{
    [Fact]
    public void Options_preserve_raw_values()
    {
        var applied = new MySqlConnectionStringBuilder(LaravelConnectionOptions.Apply("Server=db;Database=ewan;TreatTinyAsBoolean=true;GuidFormat=Char36"));

        applied.TreatTinyAsBoolean.Should().BeFalse();
        applied.GuidFormat.Should().Be(MySqlGuidFormat.None);
        applied.ConvertZeroDateTime.Should().BeTrue();
        applied.Server.Should().Be("db");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Options_reject_missing_connection_string(string? value) =>
        FluentActions.Invoking(() => LaravelConnectionOptions.Apply(value!)).Should().Throw<ArgumentException>();

    [Fact]
    public void Connection_string_comes_from_ConnectionStrings_Ewan()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Ewan"] = "Server=db;Database=ewan" })
            .Build();

        new MySqlConnectionStringBuilder(EwanConnectionString.FromConfiguration(configuration).Value).Database.Should().Be("ewan");
    }

    [Fact]
    public void Missing_connection_string_names_the_setting()
    {
        var empty = new ConfigurationBuilder().Build();

        FluentActions.Invoking(() => EwanConnectionString.FromConfiguration(empty))
            .Should().Throw<InvalidOperationException>().WithMessage("*ConnectionStrings__Ewan*");
        FluentActions.Invoking(() => EwanConnectionString.FromConfiguration(null!)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Session_applier_rejects_null_connection()
    {
        FluentActions.Invoking(() => LaravelSessionApplier.Apply(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Awaiting(() => LaravelSessionApplier.ApplyAsync(null!)).Should().ThrowAsync<ArgumentNullException>();
    }
}
