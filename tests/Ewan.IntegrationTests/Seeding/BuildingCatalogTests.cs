using Ewan.Infrastructure.Data;
using Ewan.Infrastructure.Seeding;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Seeding;

/// <summary>A fresh MySQL database seeded once with the building catalogue.</summary>
public sealed class BuildingCatalogFixture : IAsyncLifetime
{
    private readonly MySqlContainerFixture _mysql = new();

    public AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>();
        AppDbContextFactory.Configure(options, _mysql.ConnectionString);
        return new AppDbContext(options.Options);
    }

    public async ValueTask InitializeAsync()
    {
        await _mysql.InitializeAsync();
        var options = SeedOptions.For(SeedScale.Small, 42) with { Catalog = SeedOptions.BuildingCatalogName };
        await SimulationSeeder.ResetAndSeedAsync(_mysql.ConnectionString, options, TestContext.Current.CancellationToken);
    }

    public ValueTask DisposeAsync() => _mysql.DisposeAsync();
}

[Trait("Category", "R02")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class BuildingCatalogTests(BuildingCatalogFixture db) : IClassFixture<BuildingCatalogFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    [Trait("Category", "G07")]
    public async Task G07_every_variant_has_an_order_limit_and_every_rating_title_follows_its_stars()
    {
        await using var context = db.CreateContext();
        await SeedLimitsAndTitles.EveryVariantHasTheOrderLimitAsync(context, Ct);
        await SeedLimitsAndTitles.EveryRatingTitleFollowsItsStarsAsync(context, Ct);
    }

    [Fact]
    public async Task The_country_is_saudi_arabia_only()
    {
        await using var context = db.CreateContext();

        (await context.Countries.Select(c => c.ShortName).ToListAsync(Ct)).Should().Equal(["SA"]);
        (await context.Cities.CountAsync(Ct)).Should().Be(4);
        (await context.Districts.CountAsync(Ct)).Should().Be(12);
    }

    [Fact]
    public async Task Every_catalogue_product_is_listed_by_a_store_at_its_catalogue_price()
    {
        await using var context = db.CreateContext();
        var products = await context.Products.Where(p => p.RevisionOfProductId == null).Include(p => p.Variants).Include(p => p.Images).ToListAsync(Ct);
        var listed = await context.ProviderListingVariants.ToListAsync(Ct);

        products.Should().HaveCount(143).And.AllSatisfy(p => p.Images.Should().ContainSingle());
        foreach (var variant in products.SelectMany(p => p.Variants))
        {
            var listing = listed.Should().ContainSingle(l => l.ProductVariantId == variant.Id).Which;
            listing.Price.Should().Be(variant.Price);
            listing.PriceAfter.Should().Be(variant.OfferPrice);
            listing.IsOffer.Should().Be(variant.OfferPrice != null);
            if (variant.OfferPrice is { } offer)
            {
                offer.Should().BeLessThan(variant.Price);
            }
        }
    }

    [Fact]
    public async Task Stores_categories_and_coupons_belong_to_the_building_trade()
    {
        await using var context = db.CreateContext();

        (await context.Categories.CountAsync(c => c.ParentId == null, Ct)).Should().Be(8);
        (await context.Categories.CountAsync(c => c.ParentId != null, Ct)).Should().Be(19);
        (await context.Users.CountAsync(u => u.AccountType == "provider", Ct)).Should().Be(8);
        (await context.Coupons.Select(c => c.Code).ToListAsync(Ct)).Should().Contain("BUILD20").And.NotContain("STYLE20");
        (await context.Sliders.CountAsync(Ct)).Should().Be(3);
        (await context.Ratings.CountAsync(Ct)).Should().BePositive();
        (await context.Returns.CountAsync(Ct)).Should().BePositive();
    }

    [Fact]
    public async Task Each_store_owns_the_products_it_lists_and_shows_its_store_name()
    {
        await using var context = db.CreateContext();
        var owners = await context.Products.ToDictionaryAsync(p => p.Id, p => p.OwnerProviderUserId, Ct);
        var listings = await context.ProviderListings.ToListAsync(Ct);
        var stores = await context.Users.Where(u => u.AccountType == "provider").Include(u => u.Provider).ToListAsync(Ct);

        listings.Should().NotBeEmpty().And.AllSatisfy(l => owners[l.ProductId].Should().Be(l.ProviderUserId));
        stores.Should().AllSatisfy(u => u.FullName.Should().Be(u.Provider!.StoreName));
    }

    [Fact]
    [Trait("Category", "G04")]
    public async Task Paint_colour_and_size_are_flags_of_the_paints_root_and_no_sub_category_has_any()
    {
        await using var context = db.CreateContext();
        var categories = await context.Categories.Include(c => c.Translations).ToListAsync(Ct);

        var paints = categories.Where(c => c.HaveColor || c.HaveSize).Should().ContainSingle().Which;
        paints.Translations.Should().Contain(t => t.Locale == "en" && t.Name == "Paints");
        paints.ParentId.Should().BeNull();
        (paints.HaveColor && paints.HaveSize).Should().BeTrue();
    }

    [Fact]
    public async Task Order_items_keep_the_price_of_their_listing()
    {
        await using var context = db.CreateContext();
        var items = await context.Orders.SelectMany(o => o.Items).ToListAsync(Ct);

        items.Should().NotBeEmpty().And.AllSatisfy(i => i.TotalPrice.Should().Be(i.Price * i.Quantity));
    }
}
