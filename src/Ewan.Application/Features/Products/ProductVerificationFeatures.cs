using Ewan.Application.Errors;
using Ewan.Application.Features.Common;
using Ewan.Application.Persistence;
using Ewan.Application.Storage;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Products;

/// <summary><c>ProductVerificationController@show</c>.</summary>
public sealed record ShowProductVerification(string? Id, string Locale) : IRequest<VerificationView>;

/// <summary><c>ProductVerificationController@stats</c>.</summary>
public sealed record ProductVerificationStats : IRequest<VerificationCounts>;

/// <summary><c>ProductVerificationController@verify</c> (<paramref name="Approve"/>) and <c>@reject</c>, by staff member <paramref name="ReviewerId"/>.</summary>
public sealed record ReviewProduct(string? Id, bool Approve, IValidationData Input, string Locale, long ReviewerId) : IRequest<ReviewOutcome>;

/// <summary>A product row as Eloquent loads it: the product (texts, variants, images) and its categories (with texts).</summary>
public sealed record RawProduct(Product Product, IReadOnlyList<Category> Categories);

/// <summary>A file on the public disk; the endpoint prints its URL.</summary>
public sealed record PublicFile(string Path);

/// <summary>One changed field: <c>field</c>, <c>old_value</c>, <c>new_value</c>.</summary>
public sealed record FieldChange(string Field, object? Old, object? New);

/// <summary>One <c>changes</c> entry: a <c>trackable_product_fields</c> category with its changed fields.</summary>
public sealed record ChangeGroup(string Key, string Label, IReadOnlyList<FieldChange> Fields);

/// <summary>The show payload: the product with its relations, and the pending revision's changes when it has one.</summary>
public sealed record VerificationView(
    RawProduct Product, User? Provider, RawProduct? Parent, IReadOnlyList<RawProduct> Children, IReadOnlyList<ChangeGroup> Changes, Product? PendingChild);

/// <summary>The stats payload.</summary>
public sealed record VerificationCounts(int Pending, int NewPending, int UpdatesPending, int VerifiedToday, int RejectedToday);

/// <summary>
/// A review's result: <paramref name="Failure"/> is Laravel's 422 message; otherwise <paramref name="Message"/> and, when the
/// product has a live provider, the notification to send. Both are translation keys (Q-03, QC F513: Laravel answered
/// English literals in every language).
/// </summary>
public sealed record ReviewOutcome(string? Failure, string? Message, ReviewNotice? Notice);

/// <summary>What the verification notification needs: the provider, the product and the reviewer's comment.</summary>
public sealed record ReviewNotice(long ProviderUserId, string ProviderLocale, long ProductId, string ProductName, bool IsRevision, string? Comment);

/// <summary>
/// origin/release <c>Api/V2/Dashboard/Product/ProductVerificationController</c> and <c>ProductVerificationService</c>: staff
/// review the products providers create (S-035) and the revisions of verified products they send; a verified revision is
/// merged into its original (<see cref="RevisionMerge"/>).
/// </summary>
public sealed class ProductVerificationHandlers(IAppDb db, IPublicDisk disk, TimeProvider clock) :
    IRequestHandler<ShowProductVerification, VerificationView>,
    IRequestHandler<ProductVerificationStats, VerificationCounts>,
    IRequestHandler<ReviewProduct, ReviewOutcome>
{
    /// <summary><c>config('trackable_product_fields.categories')</c> without <c>percentage</c>, which no product has (decision 4).</summary>
    private static readonly (string Key, string Label, string[] Fields)[] Trackable =
    [
        ("basic_info", "Basic Information", ["ar.name", "en.name", "ar.desc", "en.desc", "code", "is_active"]),
        ("pricing", "Pricing Information", ["price", "offer_price"]),
        ("inventory", "Inventory Management", ["quantity", "limit_num"]),
        ("categorization", "Category Assignment", ["category_ids"]),
        ("media", "Media Content", ["images", "size_guide"]),
    ];

    public async ValueTask<VerificationView> Handle(ShowProductVerification request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = ProviderListingHandlers.RouteId(request.Id);
        var product = await LoadAsync(id, cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
        var provider = product.Product.OwnerProviderUserId is { } owner
            ? await db.Users.AsNoTracking().Include(u => u.Provider).SingleOrDefaultAsync(u => u.Id == owner, cancellationToken).ConfigureAwait(false)
            : null;
        var parent = product.Product.RevisionOfProductId is { } parentId ? await LoadAsync(parentId, cancellationToken).ConfigureAwait(false) : null;
        var children = new List<RawProduct>();
        foreach (var childId in await db.Products.Where(p => p.RevisionOfProductId == id).OrderBy(p => p.Id).Select(p => p.Id)
                     .ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            children.Add((await LoadAsync(childId, cancellationToken).ConfigureAwait(false))!);
        }

        // Only an original with a pending revision shows changes (the first pending revision).
        var pending = parent is null ? children.FirstOrDefault(c => c.Product.VerificationStatus == "pending") : null;
        return new VerificationView(product, provider, parent, children,
            pending is null ? [] : Changes(product, pending, request.Locale), pending?.Product);
    }

    public async ValueTask<VerificationCounts> Handle(ProductVerificationStats request, CancellationToken cancellationToken)
    {
        // whereDate(verification_date, today()): the Riyadh calendar day, stored as UTC.
        var riyadh = TimeZoneInfo.FindSystemTimeZoneById("Asia/Riyadh");
        var today = TimeZoneInfo.ConvertTimeFromUtc(clock.GetUtcNow().UtcDateTime, riyadh).Date;
        var from = TimeZoneInfo.ConvertTimeToUtc(today, riyadh);
        var to = from.AddDays(1);
        var products = db.Products.AsNoTracking();
        return new VerificationCounts(
            await products.CountAsync(p => p.VerificationStatus == "pending", cancellationToken).ConfigureAwait(false),
            await products.CountAsync(p => p.VerificationStatus == "pending" && p.RevisionOfProductId == null, cancellationToken).ConfigureAwait(false),
            await products.CountAsync(p => p.VerificationStatus == "pending" && p.RevisionOfProductId != null, cancellationToken).ConfigureAwait(false),
            await products.CountAsync(p => p.VerificationStatus == "verified" && p.ReviewedAt >= from && p.ReviewedAt < to, cancellationToken).ConfigureAwait(false),
            await products.CountAsync(p => p.VerificationStatus == "rejected" && p.ReviewedAt >= from && p.ReviewedAt < to, cancellationToken).ConfigureAwait(false));
    }

    public async ValueTask<ReviewOutcome> Handle(ReviewProduct request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var field = request.Approve ? "notes" : "rejection_reason";
        await LaravelValidator.ValidateAsync(request.Input, [new(field, (request.Approve ? "nullable" : "required") + "|string|max:1000")], request.Locale, cancellationToken)
            .ConfigureAwait(false);
        var id = ProviderListingHandlers.RouteId(request.Id);
        var product = await db.Products.Include(p => p.Translations).Include(p => p.Variants).Include(p => p.Images)
            .SingleOrDefaultAsync(p => p.Id == id, cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
        var comment = request.Input.Value(field) is { } sent ? PhpInput.Text(sent) : null;
        var revision = product.RevisionOfProductId is not null;

        await using (var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false))
        {
            product.VerificationStatus = request.Approve ? "verified" : "rejected";
            product.ReviewedByUserId = request.ReviewerId;
            product.RejectedReason = comment;
            product.ReviewedAt = clock.GetUtcNow().UtcDateTime;
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            if (request.Approve && revision)
            {
                if (await RevisionMerge.ApplyAsync(db, disk, product, cancellationToken).ConfigureAwait(false) is null)
                {
                    // Laravel throws and rolls back: the original is gone.
                    return new ReviewOutcome("dashboard.verification.apply_failed", null, null);
                }

                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        var message = (request.Approve, revision) switch
        {
            (true, true) => "dashboard.verification.update_verified",
            (true, false) => "dashboard.verification.product_verified",
            (false, true) => "dashboard.verification.update_rejected",
            _ => "dashboard.verification.product_rejected",
        };
        var provider = await db.Users.AsNoTracking().Where(u => u.Id == product.OwnerProviderUserId).Select(u => new { u.Id, u.Locale })
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        var name = product.Translations.Where(t => t.Locale == request.Locale).Select(t => t.Name).FirstOrDefault();
        return new ReviewOutcome(null, message,
            provider is null ? null : new ReviewNotice(provider.Id, provider.Locale, product.Id, string.IsNullOrEmpty(name) ? "Product" : name, revision, comment));
    }

    /// <summary>The product with the relations the show prints, or null when it does not exist (or is deleted).</summary>
    private async Task<RawProduct?> LoadAsync(long id, CancellationToken cancellationToken)
    {
        var product = await db.Products.AsNoTracking()
            .Include(p => p.Translations).Include(p => p.Variants.OrderBy(v => v.Id)).Include(p => p.Images.OrderBy(i => i.Id))
            .SingleOrDefaultAsync(p => p.Id == id, cancellationToken).ConfigureAwait(false);
        if (product is null)
        {
            return null;
        }

        var categories = await (from pc in db.ProductCategories
                                join c in db.Categories.Include(c => c.Translations) on pc.CategoryId equals c.Id
                                where pc.ProductId == id
                                orderby pc.CategoryId
                                select c).AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        return new RawProduct(product, categories);
    }

    /// <summary><c>getChangedFieldsBetweenProducts</c> with decision 4's fixes (category names, files compared by name).</summary>
    private static List<ChangeGroup> Changes(RawProduct original, RawProduct revision, string locale)
    {
        var groups = new List<ChangeGroup>();
        foreach (var (key, label, fields) in Trackable)
        {
            var changed = fields.Select(f => Change(original, revision, f, locale)).OfType<FieldChange>().ToList();
            if (changed.Count > 0)
            {
                groups.Add(new ChangeGroup(key, label, changed));
            }
        }

        return groups;
    }

    private static FieldChange? Change(RawProduct original, RawProduct revision, string field, string locale)
    {
        var (from, to) = (original.Product, revision.Product);
        switch (field)
        {
            case "code":
                // PHP's loose != : null equals "".
                return $"{from.Code}" == $"{to.Code}" ? null : new FieldChange(field, from.Code, to.Code);
            case "is_active":
                return from.IsActive == to.IsActive ? null : new FieldChange(field, from.IsActive, to.IsActive);
            case "category_ids":
                var (old, now) = (original.Categories.Select(c => c.Id).Order(), revision.Categories.Select(c => c.Id).Order());
                return old.SequenceEqual(now) ? null : new FieldChange(field, Names(original.Categories, locale), Names(revision.Categories, locale));
            case "images":
            case "size_guide":
                var option = field == "images" ? "product" : "size_guide";
                var (before, after) = (Files(from, option), Files(to, option));
                return before.SequenceEqual(after) ? null : new FieldChange(field, Shown(from, before, field), Shown(to, after, field));
            case "price":
            case "offer_price":
            case "quantity":
            case "limit_num":
                // Both first variants must exist; null differs from a number; numbers compare as floats.
                if (from.Variants.FirstOrDefault() is not { } a || to.Variants.FirstOrDefault() is not { } b)
                {
                    return null;
                }

                var (x, y) = (Number(a, field), Number(b, field));
                return x == y ? null : new FieldChange(field, x, y);
            default:
                // ar.name, en.desc...: trimmed texts; a missing translation reads null.
                var (p, c) = (Text(from, field[..2], field[3..]), Text(to, field[..2], field[3..]));
                return (p ?? "").Trim() == (c ?? "").Trim() ? null : new FieldChange(field, p, c);
        }
    }

    private static List<string?> Names(IReadOnlyList<Category> categories, string locale) =>
        categories.Select(c => c.Translations.Where(t => t.Locale == locale).Select(t => t.Name).FirstOrDefault()).ToList();

    private static List<string> Files(Product product, string option) =>
        product.Images.Where(i => i.Option == option && i.ProductVariantId == null).Select(i => i.File).ToList();

    /// <summary>The images as a list of files; the size guide as its first file (or null).</summary>
    private static object? Shown(Product product, List<string> files, string field)
    {
        var shown = files.Select(f => new PublicFile($"images/products/{product.Id}/{f}")).ToList();
        return field == "images" ? shown : shown.FirstOrDefault();
    }

    private static decimal? Number(ProductVariant variant, string field) => field switch
    {
        "price" => variant.Price,
        "offer_price" => variant.OfferPrice,
        "quantity" => variant.Quantity,
        _ => variant.LimitNum,
    };

    private static string? Text(Product product, string locale, string attribute) =>
        product.Translations.FirstOrDefault(t => t.Locale == locale) is { } text ? (attribute == "name" ? text.Name : text.Desc) : null;
}
