using Ewan.Application.Persistence;
using Ewan.Application.Storage;
using Ewan.Domain.Model;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Products;

/// <summary>
/// <c>ProductVerificationService::applyChildChangesToParent</c>: a verified revision's changes are written onto its original,
/// and the revision is removed. The caller saves and commits; shared by the V2 dashboard edit (S-037) and verification (S-038).
/// </summary>
public static class RevisionMerge
{
    /// <summary>
    /// Applies <paramref name="revision"/> — a revision the caller has just verified, loaded with translations, variants and
    /// images — to its original. Returns the original's id, or null when the original is gone (Laravel's <c>false</c>).
    /// </summary>
    public static async Task<long?> ApplyAsync(IAppDb db, IPublicDisk disk, Product revision, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(disk);
        ArgumentNullException.ThrowIfNull(revision);
        var originalId = revision.RevisionOfProductId!.Value;
        var original = await db.Products.Include(p => p.Translations).Include(p => p.Variants).Include(p => p.Images)
            .SingleOrDefaultAsync(p => p.Id == originalId, cancellationToken).ConfigureAwait(false);
        if (original is null)
        {
            return null;
        }

        // update($child->toArray()) without id, parent_id, verification_status, verified_by and the timestamps.
        original.Code = revision.Code;
        original.IsActive = revision.IsActive;
        original.Ordering = revision.Ordering;
        original.OwnerProviderUserId = revision.OwnerProviderUserId;
        original.ReviewedAt = revision.ReviewedAt;
        original.RejectedReason = revision.RejectedReason;
        foreach (var text in revision.Translations)
        {
            var target = original.Translations.FirstOrDefault(t => t.Locale == text.Locale);
            if (target is null)
            {
                target = new ProductTranslation { Locale = text.Locale };
                original.Translations.Add(target);
            }

            (target.Name, target.Desc) = (text.Name, text.Desc);
        }

        // The first variant and the first listing variant only, as Laravel. The original's listing variant keeps selling the
        // original's variant (S-037 decision 8: Laravel copied product_detail_id, pointing it at the revision's variant).
        var revisionVariant = revision.Variants.OrderBy(v => v.Id).FirstOrDefault();
        var originalVariant = original.Variants.OrderBy(v => v.Id).FirstOrDefault();
        if (revisionVariant is not null && originalVariant is not null)
        {
            (originalVariant.ColorId, originalVariant.SizeId, originalVariant.Features) = (revisionVariant.ColorId, revisionVariant.SizeId, revisionVariant.Features);
            (originalVariant.Quantity, originalVariant.LimitNum, originalVariant.Code) = (revisionVariant.Quantity, revisionVariant.LimitNum, revisionVariant.Code);
            (originalVariant.Price, originalVariant.OfferPrice) = (revisionVariant.Price, revisionVariant.OfferPrice);
            await CopyListingVariantAsync(db, revision.Id, original.Id, cancellationToken).ConfigureAwait(false);
        }

        await SyncCategoriesAsync(db, revision.Id, original.Id, cancellationToken).ConfigureAwait(false);
        CopyImages(db, disk, revision, original, revisionVariant, originalVariant);

        // $childProduct->delete(); its listing can no longer be sold.
        revision.DeletedAt = DateTime.UtcNow;
        await db.ProviderListings.Where(l => l.ProductId == revision.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.IsActive, false), cancellationToken).ConfigureAwait(false);
        return original.Id;
    }

    private static async Task CopyListingVariantAsync(IAppDb db, long revisionId, long originalId, CancellationToken cancellationToken)
    {
        var from = await FirstListingVariant(db, revisionId).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        var to = await FirstListingVariant(db, originalId).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (from is null || to is null)
        {
            return;
        }

        (to.Quantity, to.LimitNum, to.Code) = (from.Quantity, from.LimitNum, from.Code);
        (to.Price, to.IsOffer, to.PriceAfter, to.Percentage) = (from.Price, from.IsOffer, from.PriceAfter, from.Percentage);
    }

    private static IQueryable<ProviderListingVariant> FirstListingVariant(IAppDb db, long productId) =>
        db.ProviderListingVariants.Where(v => db.ProviderListings.Any(l => l.Id == v.ProviderListingId && l.ProductId == productId)).OrderBy(v => v.Id);

    private static async Task SyncCategoriesAsync(IAppDb db, long revisionId, long originalId, CancellationToken cancellationToken)
    {
        var wanted = await db.ProductCategories.Where(pc => pc.ProductId == revisionId).Select(pc => pc.CategoryId).ToListAsync(cancellationToken).ConfigureAwait(false);
        await db.ProductCategories.Where(pc => pc.ProductId == originalId && !wanted.Contains(pc.CategoryId)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        var kept = await db.ProductCategories.Where(pc => pc.ProductId == originalId).Select(pc => pc.CategoryId).ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var id in wanted.Except(kept))
        {
            db.ProductCategories.Add(new ProductCategory { ProductId = originalId, CategoryId = id });
        }
    }

    /// <summary>
    /// G-01 (ticket A1): the original's product images and size guide become the revision's, matched by option and file —
    /// a match is kept untouched (same row and file, so the ids the front ends hold stay valid), an image the revision no
    /// longer has is deleted with its file, and a revision image the original lacks is copied in. A revision holding no
    /// product image (made before G-01) leaves the original's photos: an approval never leaves a product without one.
    /// The revision's first-variant images replace the original's first-variant images, as before (S-037 decision 8).
    /// </summary>
    private static void CopyImages(IAppDb db, IPublicDisk disk, Product revision, Product original, ProductVariant? revisionVariant, ProductVariant? originalVariant)
    {
        var productImages = revision.Images.Where(i => i.ProductVariantId is null).ToList();
        var wanted = productImages.Select(i => (i.Option, i.File)).ToHashSet();
        var photos = productImages.Exists(i => i.Option == "product");
        Remove(db, disk, original, original.Images.Where(i => i.ProductVariantId is null && !wanted.Contains((i.Option, i.File)) && (photos || i.Option != "product")).ToList());
        var held = original.Images.Where(i => i.ProductVariantId is null).Select(i => (i.Option, i.File)).ToHashSet();
        Copy(disk, original, productImages.Where(i => !held.Contains((i.Option, i.File))), revision.Id, null, null);

        var variantImages = revision.Images.Where(i => revisionVariant is not null && i.ProductVariantId == revisionVariant.Id).ToList();
        if (variantImages.Count > 0 && originalVariant is not null)
        {
            Remove(db, disk, original, original.Images.Where(i => i.ProductVariantId == originalVariant.Id).ToList());
            Copy(disk, original, variantImages, revision.Id, revisionVariant!.Id, originalVariant.Id);
        }
    }

    private static void Remove(IAppDb db, IPublicDisk disk, Product original, List<ProductImage> old)
    {
        foreach (var image in old)
        {
            disk.Delete(ProviderListingHandlers.ImagePath(original.Id, image.ProductVariantId, image.File));
            original.Images.Remove(image);
            db.ProductImages.Remove(image);
        }
    }

    private static void Copy(IPublicDisk disk, Product original, IEnumerable<ProductImage> copies, long revisionId, long? fromVariant, long? toVariant)
    {
        foreach (var image in copies.OrderBy(i => i.Id))
        {
            if (disk.Read(ProviderListingHandlers.ImagePath(revisionId, fromVariant, image.File)) is { } bytes)
            {
                disk.Put(ProviderListingHandlers.ImagePath(original.Id, toVariant, image.File), bytes);
            }

            original.Images.Add(new ProductImage { ProductVariantId = toVariant, Option = image.Option, File = image.File, Sort = image.Sort });
        }
    }
}
