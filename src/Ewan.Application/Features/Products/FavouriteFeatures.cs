using Ewan.Application.Features.Auth;
using Ewan.Application.Features.Common;
using Ewan.Application.Persistence;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Products;

/// <summary>A favourited listing variant with its listing (FavouriteProductDetailResource and its FavProductResource).</summary>
public sealed record FavouriteItem(ClientVariantView Variant, ClientListingView Listing);

public sealed record FavouriteList(ClientCatalog Catalog, IReadOnlyList<FavouriteItem> Items);

/// <summary>
/// <c>favourites</c>: the viewer's favourite listing variants (the token user's, else the guest token's; none without
/// either). <see cref="VerifiedOnly"/> is V2's <c>whereHas('product', verified)</c>.
/// </summary>
public sealed record ClientFavourites(CatalogViewer Viewer, bool VerifiedOnly) : IRequest<FavouriteList>;

/// <summary>The toggle's outcome: the new state, or V2's "not available" for an unverified product.</summary>
public sealed record FavouriteToggle(bool IsFav, bool Unavailable);

/// <summary>
/// <c>products/{provider_product_detail_id}/fav</c>: validates FavRequest — whose <c>getValidatorInstance()</c> replaces
/// any body <c>provider_product_detail_id</c> with the route's — then adds or removes the favourite of the token user (else
/// the guest token).
/// </summary>
public sealed record ToggleFavourite(string RouteId, IValidationData Body, long? UserId, bool RequireVerified, string Locale) : IRequest<FavouriteToggle>;

/// <summary>origin/release <c>Api/Client/Favourite/FavouriteController</c> and its V2 twin (S-040).</summary>
public sealed class FavouriteHandlers(IAppDb db) :
    IRequestHandler<ClientFavourites, FavouriteList>,
    IRequestHandler<ToggleFavourite, FavouriteToggle>
{
    public async ValueTask<FavouriteList> Handle(ClientFavourites request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var viewer = request.Viewer;
        var token = viewer.Token;
        var favourites = viewer.UserId is { } userId
            ? db.Favourites.Where(f => f.UserId == userId && f.GuestToken == null)
            : db.Favourites.Where(f => token != null && f.UserId == null && f.GuestToken == token);
        var variants = db.ProviderListingVariants.AsNoTracking().OnSale(db).Where(v => favourites.Any(f => f.ProviderListingVariantId == v.Id));
        if (request.VerifiedOnly)
        {
            variants = variants.Where(v => db.ProviderListings.Any(l => l.Id == v.ProviderListingId
                && db.Products.Any(p => p.Id == l.ProductId && p.VerificationStatus == "verified")));
        }

        var rows = await variants.OrderBy(v => v.Id).Select(v => new { v.Id, v.ProviderListingId }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var (listings, catalog) = await ClientCatalogLoader.ListingsAsync(db, rows.Select(r => r.ProviderListingId).Distinct().ToList(), viewer, false, cancellationToken)
            .ConfigureAwait(false);
        return new FavouriteList(catalog, rows.Select(r =>
        {
            var listing = listings.Single(l => l.Id == r.ProviderListingId);
            return new FavouriteItem(listing.Variants.Single(v => v.Id == r.Id), listing);
        }).ToList());
    }

    public async ValueTask<FavouriteToggle> Handle(ToggleFavourite request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var input = new Auth.OverlayValidationData(request.Body, new Dictionary<string, object?> { ["provider_product_detail_id"] = request.RouteId });
        await LaravelValidator.ValidateAsync(input,
            [new("provider_product_detail_id", "required|exists:provider_product_details,id"), new("guest_token", "nullable|string")],
            request.Locale, cancellationToken,
            exists: (_, value, _, ct) => Exists(value, ct)).ConfigureAwait(false);
        var id = PhpInput.IntVal(input.Value("provider_product_detail_id"));
        if (request.RequireVerified)
        {
            // findOrFail(...)->product: the variant exists (validated); a gone product reads ->verification_status of null.
            var verified = await db.ProviderListingVariants.AnyAsync(v => v.Id == id && db.ProviderListings.Any(l => l.Id == v.ProviderListingId
                && db.Products.Any(p => p.Id == l.ProductId && p.VerificationStatus == "verified")), cancellationToken).ConfigureAwait(false);
            if (!verified)
            {
                return new FavouriteToggle(false, true);
            }
        }

        var token = input.Value("guest_token") is { } sent ? PhpInput.Text(sent) : null;
        var userId = request.UserId;
        var mine = userId is { } user
            ? db.Favourites.Where(f => f.UserId == user && f.GuestToken == null && f.ProviderListingVariantId == id)
            : db.Favourites.Where(f => f.UserId == null && f.GuestToken == token && f.ProviderListingVariantId == id);
        if (await mine.AnyAsync(cancellationToken).ConfigureAwait(false))
        {
            await mine.ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            return new FavouriteToggle(false, false);
        }

        db.Favourites.Add(new Favourite { UserId = userId, GuestToken = userId is null ? token : null, ProviderListingVariantId = id });
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new FavouriteToggle(true, false);
    }

    private Task<bool> Exists(object? value, CancellationToken cancellationToken)
    {
        var text = PhpInput.Text(value);
        var id = PhpInput.IsNumeric(text) ? PhpInput.IntVal(text) : -1;
        return db.ProviderListingVariants.AnyAsync(v => v.Id == id, cancellationToken);
    }
}
