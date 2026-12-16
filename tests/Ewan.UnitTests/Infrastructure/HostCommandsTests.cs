using Ewan.API.Hosting;
using Microsoft.Extensions.Configuration;

namespace Ewan.UnitTests.Infrastructure;

/// <summary>R-05: command selection and the deployment settings check.</summary>
[Trait("Category", "R05")]
public sealed class HostCommandsTests
{
    /// <summary>Later pairs override earlier ones, as configuration layers do.</summary>
    private static IConfiguration Config(params (string Key, string? Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.GroupBy(v => v.Key).Select(g => new KeyValuePair<string, string?>(g.Key, g.Last().Value))).Build();

    private static readonly (string, string?)[] Complete =
    [
        ("ConnectionStrings:Ewan", "Server=db"), ("ConnectionStrings:Redis", "redis:6379"),
        ("Laravel:JwtSecret", new string('k', 32)), ("Laravel:StorageRoot", "/data/storage"),
        ("Laravel:FilesystemDriver", "public"), ("Laravel:AppUrl", "https://api.ewan.test"),
        ("Laravel:FirebaseCredentials", "e30="), ("Laravel:SmsToken", "t"),
    ];

    [Theory]
    [InlineData(new string[0], null)]
    [InlineData(new[] { "migrate" }, "migrate")]
    [InlineData(new[] { "ready", "--x" }, "ready")]
    [InlineData(new[] { "--urls=http://+:8080" }, null)]
    [InlineData(new[] { "seed" }, null)]
    [InlineData(new[] { "import-storage", "x.zip" }, "import-storage")]
    public void Parse_picks_only_the_first_argument_as_a_known_command(string[] args, string? expected) =>
        HostCommands.Parse(args).Should().Be(expected);

    [Fact]
    public void Complete_settings_have_no_problems_or_warnings()
    {
        HostCommands.SettingProblems(Config(Complete)).Should().BeEmpty();
        HostCommands.SettingWarnings(Config(Complete)).Should().BeEmpty();
    }

    [Fact]
    public void Missing_or_weak_settings_are_each_reported()
    {
        HostCommands.SettingProblems(Config()).Should().Equal(
            "ConnectionStrings:Ewan is not set (the database).",
            "ConnectionStrings:Redis is not set (token revocation and rate limits).",
            "Laravel:JwtSecret must be at least 32 characters (signs every app token).",
            "Laravel:StorageRoot is not set (uploaded images).");
        HostCommands.SettingProblems(Config([.. Complete, ("Laravel:FilesystemDriver", "s3")]))
            .Should().Equal("Laravel:FilesystemDriver must be 'local' or 'public' (is 's3').");
        HostCommands.SettingProblems(Config([.. Complete, ("Laravel:AppUrl", " ")]))
            .Should().Equal("Laravel:AppUrl is not set (absolute image URLs on the public disk).");
        HostCommands.SettingProblems(Config([.. Complete, ("Laravel:FilesystemDriver", "local"), ("Laravel:AppUrl", null)]))
            .Should().BeEmpty("the local driver links by the request host");
        HostCommands.SettingWarnings(Config()).Should().HaveCount(2);
    }

    [Fact]
    public void The_public_disk_is_storage_root_public_or_absent()
    {
        StaticAssets.PublicDiskRoot(Config(("Laravel:StorageRoot", "store"))).Should().Be(Path.Combine(Path.GetFullPath("store"), "public"));
        StaticAssets.PublicDiskRoot(Config()).Should().BeNull();
    }

    [Fact]
    public async Task Null_arguments_are_refused()
    {
        FluentActions.Invoking(() => HostCommands.SettingProblems(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => HostCommands.SettingWarnings(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => StaticAssets.PublicDiskRoot(null!)).Should().Throw<ArgumentNullException>();
        await FluentActions.Awaiting(() => HostCommands.RunAsync("ready", null!, Config(), TextWriter.Null, CancellationToken.None)).Should().ThrowAsync<ArgumentNullException>();
    }
}
