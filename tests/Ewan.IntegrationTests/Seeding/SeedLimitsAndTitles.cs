using Ewan.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Seeding;

/// <summary>G-07 (front-end ticket C17): the seed facts both catalogues must hold.</summary>
internal static class SeedLimitsAndTitles
{
    /// <summary>Every catalogue variant (revisions included) has the store listings' order limit, 5.</summary>
    public static async Task EveryVariantHasTheOrderLimitAsync(AppDbContext context, CancellationToken ct)
    {
        var limits = await context.ProductVariants.Select(v => v.LimitNum).ToListAsync(ct);
        limits.Should().NotBeEmpty().And.OnlyContain(l => l == 5);
        (await context.ProviderListingVariants.Select(v => v.LimitNum).Distinct().ToListAsync(ct)).Should().Equal(5);
    }

    /// <summary>A rating's title follows its stars: 5 Excellent, 4 Good, 3 Poor; every star count occurs.</summary>
    public static async Task EveryRatingTitleFollowsItsStarsAsync(AppDbContext context, CancellationToken ct)
    {
        var titles = (await context.RateTitles.Include(t => t.Translations).ToListAsync(ct))
            .ToDictionary(t => t.Id, t => t.Translations.Single(x => x.Locale == "en").Name);
        var ratings = await context.Ratings.Select(r => new { r.Rate, r.RateTitleId }).ToListAsync(ct);
        ratings.Select(r => (int)r.Rate).Distinct().Should().BeEquivalentTo([3, 4, 5], "every mapping is exercised");
        ratings.Should().OnlyContain(r => r.RateTitleId.HasValue && titles[r.RateTitleId.Value] == ((int)r.Rate == 5 ? "Excellent" : (int)r.Rate == 4 ? "Good" : "Poor"));
    }
}
