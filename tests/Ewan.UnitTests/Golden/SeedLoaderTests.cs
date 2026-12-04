using Ewan.Golden;

namespace Ewan.UnitTests.Golden;

/// <summary>Spec S-004: seeds compose a base snapshot with setting-branch overlays.</summary>
[Trait("Category", "S004")]
public sealed class SeedLoaderTests
{
    [Fact]
    public void Base_and_overlays_are_concatenated_in_order()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(dir, "overlays"));
            File.WriteAllText(Path.Combine(dir, "full.sql"), "BASE;");
            File.WriteAllText(Path.Combine(dir, "overlays", "sms-on.sql"), "SMS;");
            File.WriteAllText(Path.Combine(dir, "overlays", "shipping-city.sql"), "CITY;");

            SeedLoader.Read(dir, "full").Should().Be("BASE;");
            SeedLoader.Read(dir, "full + sms-on+shipping-city").Should().Be("BASE;\nSMS;\nCITY;");
            FluentActions.Invoking(() => SeedLoader.Read(dir, "full+missing")).Should().Throw<FileNotFoundException>().WithMessage("*missing*");
            FluentActions.Invoking(() => SeedLoader.Read(dir, " ")).Should().Throw<ArgumentException>();
            FluentActions.Invoking(() => SeedLoader.Read("", "full")).Should().Throw<ArgumentException>();
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Theory]
    [InlineData("full")]
    [InlineData("full+sms-on")]
    [InlineData("full+shipping-city")]
    [InlineData("full+no-commission")]
    [InlineData("full+verification-email")]
    [InlineData("minimal")]
    public void Committed_seeds_resolve(string seed)
    {
        var seeds = Path.Combine(Ewan.UnitTests.Infrastructure.RepoPaths.Root, "tests", "Ewan.ContractTests", "Seeds");
        SeedLoader.Read(seeds, seed).Should().NotBeNullOrWhiteSpace();
    }
}
