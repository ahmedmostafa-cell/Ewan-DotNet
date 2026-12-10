using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Compat.Throttle;
using Ewan.API.Endpoints.Countries;
using Ewan.API.Endpoints.Products;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Coupons;
using Ewan.Application.Localization;
using Ewan.Application.SideEffects;
using Ewan.Application.Storage;
using Ewan.Domain.Model;
using Mediator;

namespace Ewan.API.Endpoints.Coupons;

/// <summary>S-042: the dashboard coupon CRUD and the client coupon list (<c>check_coupon</c> lives with the cart).</summary>
public static class CouponEndpoints
{
    private const string Banner = "/dashboardAssets/images/banner/banner-2.jpg";

    public static IEndpointRouteBuilder MapCoupons(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var dashboard = routes.MapDashboard().RequireLaravelAuth();
        dashboard.MapGet("/api/dashboard/coupon", async (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) =>
        {
            var input = http.LaravelInput();
            var page = await mediator.Send(new DashboardCoupons(LaravelPaginator.CurrentPage(input.Get("page")), input.Get("start_at"), input.Get("end_at"), input.Get("code")),
                http.RequestAborted);
            var root = ProviderProductEndpoints.Root(http);
            return Page(page, page.Items.Select(c => (object?)SimpleCoupon(c, root, disk)), http, locale);
        });
        dashboard.MapPost("/api/dashboard/coupon", (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, INotificationWriter notifications, IPushNotifier push) =>
            Save(null, http, mediator, locale, disk, notifications, push));
        dashboard.MapGet("/api/dashboard/coupon/{coupon}", async (string coupon, HttpContext http, IMediator mediator, IPublicDisk disk) =>
        {
            var found = await mediator.Send(new FindCoupon(Id(coupon)), http.RequestAborted);
            return Single(await WithAudienceAsync(Coupon(found, ProviderProductEndpoints.Root(http), disk), found.Id, mediator, http.RequestAborted), "", StatusCodes.Status200OK);
        });
        dashboard.MapMethods("/api/dashboard/coupon/{coupon}", ["PUT", "PATCH"],
            (string coupon, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, INotificationWriter notifications, IPushNotifier push) =>
                Save(Id(coupon), http, mediator, locale, disk, notifications, push));
        dashboard.MapDelete("/api/dashboard/coupon/{coupon}", async (string coupon, HttpContext http, IMediator mediator, RequestLocale locale) =>
            await mediator.Send(new DestroyCoupon(Id(coupon)), http.RequestAborted)
                ? new PhpJsonResult(Php.Obj(("status", "success"), ("data", null), ("messages", LaravelTranslator.Default.Get("dashboard.messages.deleted_successfully", locale.Value))))
                : Failed(locale));

        routes.MapLaravelApi().MapGet("/api/client/coupons", async (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth) =>
        {
            var user = await auth.UserAsync(http.RequestAborted);
            var page = await mediator.Send(new ClientCoupons(LaravelPaginator.CurrentPage(http.LaravelInput().Get("page")), user?.Id), http.RequestAborted);
            var root = ProviderProductEndpoints.Root(http);
            return Page(page, page.Items.Select(c => (object?)ClientCoupon(c, root, disk)), http, locale);
        });
        return routes;
    }

    private static async Task<IResult> Save(long? id, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk,
        INotificationWriter notifications, IPushNotifier push)
    {
        var saved = await mediator.Send(new SaveCoupon(id, new LaravelValidationData(http.LaravelInput()), locale.Value), http.RequestAborted);
        if (saved is null)
        {
            return Failed(locale);
        }

        var item = await WithAudienceAsync(Coupon(saved.Coupon, ProviderProductEndpoints.Root(http), disk), saved.Coupon.Id, mediator, http.RequestAborted);
        if (saved.PrintsInactive)
        {
            item.Set("is_active", false);
        }

        await NotifyAsync(saved, notifications, push, http.RequestAborted);

        return id is null
            ? Single(item, LaravelTranslator.Default.Get("dashboard.messages.success_add", locale.Value), StatusCodes.Status201Created)
            : Single(item, LaravelTranslator.Default.Get("dashboard.messages.success_update", locale.Value), StatusCodes.Status200OK);
    }

    /// <summary>Dashboard <c>SimpleCouponResource</c>: falsy values print null.</summary>
    private static PhpMap SimpleCoupon(Coupon c, string root, IPublicDisk disk) => Php.Obj(
        ("id", c.Id),
        ("image", Image(c, root, disk)),
        ("code", CountryResources.Nullable(c.Code)),
        ("start_at", Format(c.StartAt, "Y-m-d")),
        ("end_at", Format(c.EndAt, "Y-m-d")),
        ("start_time", Format(c.StartAt, "H:i")),
        ("end_time", Format(c.EndAt, "H:i")),
        ("is_active", c.IsActive),
        ("discount_type", CountryResources.Nullable(c.DiscountType)),
        ("discount_amount", c.DiscountAmount == 0 ? null : (double)c.DiscountAmount),
        ("max_discount", Truncated(c.MaxDiscount) is var max and not 0 ? max : null),
        ("max_used_num", c.MaxUsedNum.GetValueOrDefault() is var num and not 0 ? (long)num : null),
        ("max_used_for_user", c.MaxUsedForUser.GetValueOrDefault() is var perUser and not 0 ? (long)perUser : null),
        ("addtion_options", CountryResources.Nullable(c.AdditionOptions)),
        ("applly_coupon_on", null),
        ("created_at", CountryResources.Date(c.CreatedAt)));

    /// <summary>
    /// Dashboard <c>CouponResource</c>: casts print 0 / "" for nulls; the misspelled <c>applly_coupon_on</c> it tests is never
    /// set, so the product and category lists are always empty.
    /// </summary>
    private static PhpMap Coupon(Coupon c, string root, IPublicDisk disk) => Php.Obj(
        ("id", c.Id),
        ("image", Image(c, root, disk)),
        ("code", c.Code),
        ("start_at", Format(c.StartAt, "Y-m-d")),
        ("end_at", Format(c.EndAt, "Y-m-d")),
        ("start_time", Format(c.StartAt, "H:i")),
        ("end_time", Format(c.EndAt, "H:i")),
        ("is_active", c.IsActive),
        ("discount_type", c.DiscountType),
        ("discount_amount", (double)c.DiscountAmount),
        ("max_discount", Truncated(c.MaxDiscount)),
        ("max_used_num", (long)c.MaxUsedNum.GetValueOrDefault()),
        ("max_used_for_user", (long)c.MaxUsedForUser.GetValueOrDefault()),
        ("addtion_options", PhpInput.Text(c.AdditionOptions)),
        ("apply_coupon_on", c.ApplyCouponOn),
        ("apply_on_product", Php.List([])),
        ("applly_on_category", Php.List([])),
        ("created_at", CountryResources.Date(c.CreatedAt)));

    /// <summary>F-08 decision 6: the audience after the resource's fields (additive; FE-46).</summary>
    private static async Task<PhpMap> WithAudienceAsync(PhpMap item, long id, IMediator mediator, CancellationToken cancellationToken)
    {
        var audience = await mediator.Send(new FindCouponAudience(id), cancellationToken);
        item.Set("audience", audience.Audience);
        item.Set("user_ids", Php.List([.. audience.UserIds.Select(u => (object?)u)]));
        item.Set("segments", Php.List([.. audience.Segments.Select(g => (object?)g)]));
        return item;
    }

    /// <summary>F-08 decision 5: each user told of a targeted coupon gets a database notification and a push in the user's language.</summary>
    private static async Task NotifyAsync(SavedCoupon saved, INotificationWriter notifications, IPushNotifier push, CancellationToken cancellationToken)
    {
        var coupon = saved.Coupon;
        var replace = new Dictionary<string, string> { ["code"] = coupon.Code };
        string Title(string locale) => LaravelTranslator.Default.Get("api.coupons.targeted_title", locale);
        string Body(string locale) => LaravelTranslator.Default.Get("api.coupons.targeted_body", locale, replace);
        var data = PhpJson.Serialize(Php.Obj(("title", Php.Obj(("ar", Title("ar")), ("en", Title("en")))), ("body", Php.Obj(("ar", Body("ar")), ("en", Body("en")))),
            ("notify_type", "coupon"), ("notify_id", coupon.Id)));
        foreach (var recipient in saved.Notify)
        {
            await notifications.WriteAsync(@"App\Notifications\CouponTargetNotification", (ulong)recipient.UserId, data, cancellationToken);
        }

        foreach (var language in saved.Notify.GroupBy(r => r.Locale))
        {
            await push.PushAsync(Title(language.Key), Body(language.Key), language.Select(r => (ulong)r.UserId).ToList(), PushData.Of("coupon", id: coupon.Id), cancellationToken);
        }
    }

    /// <summary>Client <c>Coupon/CouponResource</c>.</summary>
    private static PhpMap ClientCoupon(Coupon c, string root, IPublicDisk disk) => Php.Obj(
        ("id", c.Id),
        ("code", c.Code),
        ("discount_type", CountryResources.Nullable(c.DiscountType)),
        ("discount_amount", c.DiscountAmount == 0 ? null : (double)c.DiscountAmount),
        ("start_at", Format(c.StartAt, "Y-m-d")),
        ("end_at", Format(c.EndAt, "Y-m-d")),
        ("image", Image(c, root, disk)),
        ("applly_coupon_on", ""));

    /// <summary><c>getImageAttribute</c>: the uploaded image, else the dashboard banner.</summary>
    private static string Image(Coupon c, string root, IPublicDisk disk) =>
        c.ImageFile is { } file ? disk.Url($"images/{CouponHandlers.ImageFolder}/{file}", root) : root + Banner;

    private static string? Format(DateTime? utc, string format) => utc is { } value
        ? LaravelDates.Format(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(value, DateTimeKind.Utc), LaravelDates.Riyadh), format)
        : null;

    /// <summary>PHP <c>(int)</c> of a double column (null → 0).</summary>
    private static long Truncated(decimal? value) => (long)decimal.Truncate(value.GetValueOrDefault());

    private static PhpJsonResult Page(CouponPage page, IEnumerable<object?> items, HttpContext http, RequestLocale locale) =>
        new(LaravelPaginator.ResourceCollection(items.ToList(), page.Total, page.PerPage, page.Page, PageUrl.Of(http), locale.Value,
            Php.Obj(("status", "success"), ("message", ""))));

    private static PhpJsonResult Single(PhpMap item, string message, int status) =>
        new(Php.Obj(("data", item), ("status", "success"), ("message", message)), status);

    private static PhpJsonResult Failed(RequestLocale locale) =>
        new(Php.Obj(("status", "fail"), ("data", null), ("messages", LaravelTranslator.Default.Get("dashboard.messages.something_went_wrong_please_try_again", locale.Value))),
            StatusCodes.Status422UnprocessableEntity);

    private static long Id(string value) =>
        long.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id) ? id : -1;
}
