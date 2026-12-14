using Ewan.Application.Features.Countries;
using Ewan.Application.Persistence;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Categories;

public sealed record FeatureValueView(long Id, IReadOnlyDictionary<string, string?> Names);

public sealed record FeatureView(long Id, IReadOnlyDictionary<string, string?> Names, IReadOnlyList<long> CategoryIds, IReadOnlyList<FeatureValueView> Values);

/// <summary>
/// Dashboard <c>get_categories_features</c>: every color; the sizes and features of the <b>first</b> requested category and
/// its ancestors (Laravel discards its own <c>merge()</c> result for the others), de-duplicated. G-04 (C9): colours only
/// when that category's root has <c>have_color</c>, sizes only when it has <c>have_size</c> — the options the product
/// save accepts; with no valid category, every colour as before.
/// </summary>
public sealed record CategoriesFeatures(IReadOnlyList<long> CategoryIds) : IRequest<CategoryFeatureBundle>;

public sealed record CategoryFeatureBundle(CategoryCatalog Catalog, IReadOnlyList<ColorDetail> Colors, IReadOnlyList<SizeDetail> Sizes, IReadOnlyList<FeatureView> Features);

public sealed record ClientView(long Id, string FullName, string? Email, string PhoneCode, string Phone, string? AvatarFile, int NumberOfOrders, string AccountType, bool IsActive, CountryView? Country,
    bool IsBanned = false, string? BanReason = null);

/// <summary>Provider <c>provider_clients</c>: the clients who ordered from the provider (none for a guest).</summary>
public sealed record ProviderClients(long? ProviderUserId) : IRequest<IReadOnlyList<ClientView>>;

public sealed class CategoryExtraHandlers(IAppDb db) :
    IRequestHandler<CategoriesFeatures, CategoryFeatureBundle>,
    IRequestHandler<ProviderClients, IReadOnlyList<ClientView>>
{
    public async ValueTask<CategoryFeatureBundle> Handle(CategoriesFeatures request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var catalog = await CategoryCatalog.LoadAsync(db, cancellationToken).ConfigureAwait(false);
        var colors = (await db.Colors.AsNoTracking().Include(c => c.Translations).OrderBy(c => c.Id).ToListAsync(cancellationToken).ConfigureAwait(false))
            .Select(c => new ColorDetail(c.Id, c.Hex, c.ImageFile, c.Ordering, c.Translations.ToDictionary(t => t.Locale, t => t.Name, StringComparer.Ordinal))).ToList();

        var first = request.CategoryIds.Select(catalog.Find).OfType<CategoryNode>().OrderBy(n => n.Id).FirstOrDefault();
        var root = first is null ? null : catalog.Root(first);
        if (root is { HaveColor: false })
        {
            colors = [];
        }

        var chain = new List<long>();
        for (var node = first; node is not null; node = catalog.Parent(node))
        {
            chain.Add(node.Id);
        }

        var sizeLinks = await db.CategorySizes.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        List<long> sizeIds = root is { HaveSize: false } ? [] : chain.SelectMany(c => sizeLinks.Where(l => l.CategoryId == c).Select(l => l.SizeId)).Distinct().ToList();
        var sizes = await db.Sizes.AsNoTracking().Include(s => s.Translations).Where(s => sizeIds.Contains(s.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);

        var featureLinks = await db.CategoryFeatures.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        var featureIds = chain.SelectMany(c => featureLinks.Where(l => l.CategoryId == c).Select(l => l.FeatureId)).Distinct().ToList();
        var features = await db.Features.AsNoTracking().Include(f => f.Translations).Include(f => f.Values).ThenInclude(v => v.Translations)
            .Where(f => featureIds.Contains(f.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);

        return new CategoryFeatureBundle(
            catalog,
            colors,
            sizeIds.Select(id => sizes.Single(s => s.Id == id)).Select(s => new SizeDetail(s.Id, s.Ordering,
                s.Translations.ToDictionary(t => t.Locale, t => new SizeText(t.Name, t.Tag, t.Desc), StringComparer.Ordinal),
                sizeLinks.Where(l => l.SizeId == s.Id).Select(l => l.CategoryId).ToList())).ToList(),
            featureIds.Select(id => features.Single(f => f.Id == id)).Select(f => new FeatureView(f.Id, Names(f.Translations.Select(t => (t.Locale, t.Name))),
                featureLinks.Where(l => l.FeatureId == f.Id).Select(l => l.CategoryId).ToList(),
                f.Values.OrderBy(v => v.Id).Select(v => new FeatureValueView(v.Id, Names(v.Translations.Select(t => (t.Locale, t.Name))))).ToList())).ToList());
    }

    public async ValueTask<IReadOnlyList<ClientView>> Handle(ProviderClients request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.ProviderUserId is not { } provider)
        {
            return [];
        }

        var clientIds = await db.Orders.AsNoTracking().Where(o => o.ProviderUserId == provider).Select(o => o.UserId).Distinct().ToListAsync(cancellationToken).ConfigureAwait(false);
        var users = await db.Users.AsNoTracking().Where(u => clientIds.Contains(u.Id)).OrderBy(u => u.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        var orderCounts = await db.Orders.AsNoTracking().Where(o => clientIds.Contains(o.UserId)).GroupBy(o => o.UserId)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken).ConfigureAwait(false);
        var countryIds = users.Select(u => u.CountryId).OfType<long>().Distinct().ToList();
        var countries = (await db.Countries.AsNoTracking().Include(c => c.Translations).Where(c => countryIds.Contains(c.Id)).ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToDictionary(c => c.Id, CountryView.From);
        return users.Select(u => new ClientView(u.Id, u.FullName, u.Email, u.PhoneCode, u.Phone, u.AvatarFile, orderCounts.GetValueOrDefault(u.Id),
            u.AccountType, u.IsActive, countries.GetValueOrDefault(u.CountryId ?? 0))).ToList();
    }

    private static Dictionary<string, string?> Names(IEnumerable<(string Locale, string? Name)> translations) =>
        translations.ToDictionary(t => t.Locale, t => t.Name, StringComparer.Ordinal);
}
