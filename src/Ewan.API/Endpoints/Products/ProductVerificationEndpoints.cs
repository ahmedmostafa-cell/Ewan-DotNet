using System.Globalization;
using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.Application.Features.Products;
using Ewan.Application.Localization;
using Ewan.Application.SideEffects;
using Ewan.Application.Storage;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;

namespace Ewan.API.Endpoints.Products;

/// <summary>
/// S-038: <c>Api/V2/Dashboard/Product/ProductVerificationController</c>. The show prints Eloquent's raw arrays (columns,
/// translated attributes and the loaded relations) with Laravel's column names; columns the new schema does not keep print
/// their Laravel defaults (decision 2).
/// </summary>
public static class ProductVerificationEndpoints
{
    private const string Prefix = "/api/v2/dashboard/verification";

    public static void Map(RouteGroupBuilder dashboard)
    {
        ArgumentNullException.ThrowIfNull(dashboard);
        dashboard.MapGet(Prefix + "/products/{id}", Show);
        dashboard.MapGet(Prefix + "/stats", async (HttpContext http, IMediator mediator) =>
        {
            var counts = await mediator.Send(new ProductVerificationStats(), http.RequestAborted);
            return new PhpJsonResult(Php.Obj(
                ("status", "success"),
                ("data", Php.Obj(("total_pending", counts.Pending), ("new_products_pending", counts.NewPending), ("updates_pending", counts.UpdatesPending),
                    ("total_verified_today", counts.VerifiedToday), ("total_rejected_today", counts.RejectedToday))),
                ("message", "")));
        });
        dashboard.MapPost(Prefix + "/products/{id}/verify", (string id, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk,
            IPushNotifier push, INotificationWriter notifications) => Review(id, true, http, mediator, locale, auth, disk, push, notifications));
        dashboard.MapPost(Prefix + "/products/{id}/reject", (string id, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk,
            IPushNotifier push, INotificationWriter notifications) => Review(id, false, http, mediator, locale, auth, disk, push, notifications));
    }

    private static async Task<IResult> Show(string id, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var view = await mediator.Send(new ShowProductVerification(id, locale.Value), http.RequestAborted);
        var root = Root(http);
        var product = Row(view.Product.Product, locale.Value);
        product.Set("provider", view.Provider is { } provider ? User(provider, root, disk) : null);
        product.Set("parent", view.Parent is { } parent ? WithRelations(parent, locale.Value, details: true, categories: true, media: true) : null);
        product.Set("children", Php.List(view.Children.Select(c => (object?)WithRelations(c, locale.Value, details: true, categories: true, media: false))));
        product.Set("categories", Categories(view.Product, locale.Value));
        product.Set("product_details", Details(view.Product.Product));
        product.Set("media", Media(view.Product.Product));
        product.Set("translations", Translations(view.Product.Product));

        PhpMap? pending = null;
        if (view.PendingChild is { } child)
        {
            pending = Row(child, locale.Value);
            pending.Set("translations", Translations(child));
        }

        return new PhpJsonResult(Php.Obj(
            ("status", "success"),
            ("data", Php.Obj(
                ("product", product),
                ("is_child", view.Product.Product.RevisionOfProductId is not null),
                ("verification_status", view.Product.Product.VerificationStatus),
                ("changes", Changes(view.Changes, root, disk)),
                ("pending_child", pending),
                ("has_pending_children", pending is not null))),
            ("message", "")));
    }

    private static async Task<IResult> Review(string id, bool approve, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk,
        IPushNotifier push, INotificationWriter notifications)
    {
        var reviewer = await auth.RequireUserAsync(http.RequestAborted);
        var outcome = await mediator.Send(new ReviewProduct(id, approve, new LaravelValidationData(http.LaravelInput()), locale.Value, reviewer.Id), http.RequestAborted);
        if (outcome.Failure is { } failure)
        {
            return new PhpJsonResult(Php.Obj(("status", "fail"), ("data", null), ("message", LaravelTranslator.Default.Get(failure, locale.Value))), StatusCodes.Status422UnprocessableEntity);
        }

        if (outcome.Notice is { } notice)
        {
            await NotifyAsync(notice, approve, reviewer, Root(http), disk, push, notifications, http.RequestAborted);
        }

        return new PhpJsonResult(Php.Obj(("status", "success"), ("data", null), ("message", LaravelTranslator.Default.Get(outcome.Message!, locale.Value))));
    }

    /// <summary>
    /// <c>sendVerificationApprovedNotification</c> / <c>sendVerificationRejectedNotification</c>: the push (in the provider's
    /// locale), then the database row, of <c>ProductVerification{Approved,Rejected}Notification</c>.
    /// </summary>
    private static async Task NotifyAsync(ReviewNotice notice, bool approve, User reviewer, string root, IPublicDisk disk, IPushNotifier push,
        INotificationWriter notifications, CancellationToken cancellationToken)
    {
        var (titleEn, titleAr) = approve
            ? ("Product Verification Approved", "تم قبول التحقق من المنتج")
            : ("Product Verification Rejected", "تم رفض التحقق من المنتج");
        // The comment when there is one; a rejection always has one (its required reason), so only approvals fall back.
        var (bodyEn, bodyAr) = notice.Comment is { } comment
            ? (comment, comment)
            : notice.IsRevision
                ? ("Your product update has been approved and applied successfully.", "تم قبول تحديث منتجك وتطبيقه بنجاح.")
                : ("Your product has been verified and is now live.", "تم التحقق من منتجك وهو الآن متاح.");
        var arabic = notice.ProviderLocale == "ar";
        await push.PushAsync(arabic ? titleAr : titleEn, arabic ? bodyAr : bodyEn, [(ulong)notice.ProviderUserId],
            PushData.Of("product_verification", approve ? "approved" : "rejected", notice.ProductId), cancellationToken);

        var data = Php.Obj(
            ("sender_data", Php.Obj(("id", reviewer.Id), ("full_name", reviewer.FullName), ("avatar", Avatar(reviewer, root, disk)))),
            ("title", Php.Obj(("en", titleEn), ("ar", titleAr))),
            ("body", Php.Obj(("en", bodyEn), ("ar", bodyAr))),
            ("notify_type", "product_verification"),
            ("notify_status", approve ? "approved" : "rejected"),
            ("notify_id", notice.ProductId),
            ("product_name", notice.ProductName));
        if (approve)
        {
            data.Set("is_child_product", notice.IsRevision);
            data.Set("verification_message", notice.Comment);
        }
        else
        {
            data.Set("verification_message", notice.Comment);
            data.Set("is_child_product", notice.IsRevision);
        }

        var type = approve ? "ProductVerificationApprovedNotification" : "ProductVerificationRejectedNotification";
        await notifications.WriteAsync(@"App\Notifications\Product\" + type, (ulong)notice.ProviderUserId, PhpJson.Serialize(data), cancellationToken);
    }

    /// <summary>The <c>changes</c> map: category key → label and fields; files print as URLs; empty is <c>[]</c>.</summary>
    private static PhpMap Changes(IReadOnlyList<ChangeGroup> groups, string root, IPublicDisk disk)
    {
        var map = new PhpMap();
        foreach (var group in groups)
        {
            map.Set(group.Key, Php.Obj(
                ("label", group.Label),
                ("fields", Php.List(group.Fields.Select(f => (object?)Php.Obj(
                    ("field", f.Field), ("old_value", Value(f.Old, root, disk)), ("new_value", Value(f.New, root, disk))))))));
        }

        return map;
    }

    private static object? Value(object? value, string root, IPublicDisk disk) => value switch
    {
        PublicFile file => disk.Url(file.Path, root),
        IEnumerable<PublicFile> files => Php.List(files.Select(f => (object?)disk.Url(f.Path, root))),
        IEnumerable<string?> names => Php.List(names.Select(n => (object?)n)),
        _ => value,
    };

    /// <summary>The product's attributes (<c>toArray()</c> before relations): columns, then the translated name and desc.</summary>
    private static PhpMap Row(Product product, string locale)
    {
        var text = product.Translations.FirstOrDefault(t => t.Locale == locale);
        return Php.Obj(
            ("id", product.Id),
            ("provider_id", product.OwnerProviderUserId),
            ("is_active", product.IsActive),
            ("ordering", product.Ordering),
            ("number_of_request_for_provider", 0),
            ("number_of_request_for_client", 0),
            ("added_by_id", null),
            ("rate_avg_for_provider", 0),
            ("rate_avg_for_client", 0),
            ("code", product.Code),
            ("deleted_at", Json(product.DeletedAt)),
            ("created_at", Json(product.CreatedAt)),
            ("updated_at", Json(product.UpdatedAt)),
            ("parent_id", product.RevisionOfProductId),
            ("verification_status", product.VerificationStatus),
            ("verification_date", Json(product.ReviewedAt)),
            ("verification_comment", product.RejectedReason),
            ("verified_by", product.ReviewedByUserId),
            ("name", text?.Name),
            ("desc", text?.Desc));
    }

    private static PhpMap WithRelations(RawProduct row, string locale, bool details, bool categories, bool media)
    {
        var map = Row(row.Product, locale);
        if (details)
        {
            map.Set("product_details", Details(row.Product));
        }

        if (categories)
        {
            map.Set("categories", Categories(row, locale));
        }

        if (media)
        {
            map.Set("media", Media(row.Product));
        }

        map.Set("translations", Translations(row.Product));
        return map;
    }

    private static PhpMap Details(Product product) => Php.List(product.Variants.Select(v => (object?)Php.Obj(
        ("id", v.Id),
        ("product_id", v.ProductId),
        ("color_id", v.ColorId),
        ("color_data", null),
        ("size_id", v.SizeId),
        ("size_data", null),
        ("features", RequestInputReader.JsonColumn(v.Features)),
        ("quantity", v.Quantity),
        ("limit_num", v.LimitNum),
        ("price", v.Price),
        ("offer_price", v.OfferPrice),
        ("rate_avg_for_provider", 0),
        ("rate_avg_for_client", 0),
        ("code", v.Code),
        ("deleted_at", Json(v.DeletedAt)),
        ("created_at", Json(v.CreatedAt)),
        ("updated_at", Json(v.UpdatedAt)))));

    private static PhpMap Media(Product product) => Php.List(product.Images.Select(i => (object?)Php.Obj(
        ("id", i.Id),
        ("product_id", i.ProductId),
        ("product_details_id", i.ProductVariantId),
        ("color_id", null),
        ("media", i.File),
        ("media_type", null),
        ("short_link", null),
        ("option", i.Option),
        ("deleted_at", null),
        ("created_at", Json(i.CreatedAt)),
        ("updated_at", Json(i.UpdatedAt)))));

    private static PhpMap Translations(Product product) => Php.List(product.Translations.OrderBy(t => t.Locale, StringComparer.Ordinal).Select(t => (object?)Php.Obj(
        ("id", t.Id), ("product_id", t.ProductId), ("name", t.Name), ("desc", t.Desc), ("locale", t.Locale))));

    /// <summary>Each category's columns (flags as integers), its translated name/slug/desc, the pivot and its translations.</summary>
    private static PhpMap Categories(RawProduct row, string locale) => Php.List(row.Categories.Select(c =>
    {
        var texts = c.Translations.Where(t => t.Locale == locale).ToList();
        return (object?)Php.Obj(
            ("id", c.Id),
            ("is_active", Int(c.IsActive)),
            ("parent_id", c.ParentId),
            ("ordering", c.Ordering),
            ("added_by_id", null),
            ("provider_add_product", Int(c.ProviderAddProduct)),
            ("have_color", Int(c.HaveColor)),
            ("have_size", Int(c.HaveSize)),
            ("deleted_at", Json(c.DeletedAt)),
            ("created_at", Json(c.CreatedAt)),
            ("updated_at", Json(c.UpdatedAt)),
            ("name", texts.Select(t => t.Name).FirstOrDefault()),
            ("slug", texts.Select(t => t.Slug).FirstOrDefault()),
            ("desc", texts.Select(t => t.Desc).FirstOrDefault()),
            ("pivot", Php.Obj(("product_id", row.Product.Id), ("category_id", c.Id))),
            ("translations", Php.List(c.Translations.OrderBy(t => t.Locale, StringComparer.Ordinal).Select(t => (object?)Php.Obj(
                ("id", t.Id), ("category_id", t.CategoryId), ("name", t.Name), ("tag", t.Tag), ("slug", t.Slug), ("desc", t.Desc), ("locale", t.Locale))))));
    }));

    /// <summary>
    /// The provider's <c>User</c> array (hidden columns removed, <c>avatar</c>/<c>image</c>/<c>name</c> appended). The one-time
    /// codes print null (decision 3); columns the new schema drops print their Laravel defaults.
    /// </summary>
    private static PhpMap User(User user, string root, IPublicDisk disk)
    {
        var avatar = Avatar(user, root, disk);
        return Php.Obj(
            ("id", user.Id),
            ("full_name", user.FullName),
            ("email", user.Email),
            ("email_verified_at", Json(user.EmailVerifiedAt)),
            ("phone_verified_at", Json(user.PhoneVerifiedAt)),
            ("phone_code", user.PhoneCode),
            ("phone", user.Phone),
            ("whatsapp", null),
            ("image", avatar),
            ("cover", null),
            ("is_active", Int(user.IsActive)),
            ("is_admin_active_user", Int(user.AccountType != "provider")),
            ("is_ban", Int(user.IsBanned)),
            ("ban_reason", user.BanReason),
            ("reset_code", null),
            ("verified_code", null),
            ("user_type", user.AccountType),
            ("gender", user.Gender),
            ("rate_avg", 0),
            ("referral_code", null),
            ("register_complete_step", user.Provider?.RegisterCompleteStep),
            ("deleted_at", Json(user.DeletedAt)),
            ("created_at", Json(user.CreatedAt)),
            ("updated_at", Json(user.UpdatedAt)),
            ("role_id", user.RoleId),
            ("locale", user.Locale),
            ("avatar", avatar),
            ("name", user.FullName));
    }

    /// <summary>A flag as the integer column Laravel prints (no cast).</summary>
    private static int Int(bool flag) => Convert.ToInt32(flag);

    private static string Avatar(User user, string root, IPublicDisk disk) =>
        user.AvatarFile is { } avatar ? disk.Url("images/user/" + avatar, root) : root + "/dashboardAssets/images/backgrounds/avatar.jpg";

    /// <summary>Carbon <c>toJSON()</c> of a stored (UTC, whole-second) timestamp.</summary>
    private static string? Json(DateTime? utc) =>
        utc?.ToString("yyyy-MM-dd'T'HH:mm:ss'.000000Z'", CultureInfo.InvariantCulture);

    private static string Root(HttpContext http) => http.Request.Scheme + "://" + http.Request.Host.ToUriComponent();
}
