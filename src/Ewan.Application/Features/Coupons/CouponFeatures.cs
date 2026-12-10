using System.Globalization;
using Ewan.Application.Errors;
using Ewan.Application.Features.Auth;
using Ewan.Application.Features.Common;
using Ewan.Application.Persistence;
using Ewan.Application.Storage;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Coupons;

public sealed record CouponPage(IReadOnlyList<Coupon> Items, long Total, int PerPage, int Page);

/// <summary>Dashboard <c>GET coupon</c>: <c>start_at</c> / <c>end_at</c> (that Riyadh day), <c>code</c> (LIKE), newest first, 15 a page.</summary>
public sealed record DashboardCoupons(int Page, object? StartAt, object? EndAt, object? Code) : IRequest<CouponPage>;

/// <summary>Dashboard <c>GET coupon/{id}</c>.</summary>
public sealed record FindCoupon(long Id) : IRequest<Coupon>;

/// <summary>Dashboard <c>POST coupon</c> (<see cref="Id"/> null) and <c>PUT coupon/{id}</c> (CouponRequest); null when the update fails.</summary>
public sealed record SaveCoupon(long? Id, IValidationData Input, string Locale) : IRequest<SavedCoupon?>;

/// <summary>
/// The saved coupon. <see cref="PrintsInactive"/>: a store without <c>is_active</c> prints <c>false</c> — Laravel answers with
/// the in-memory model, which lacks the attribute — while the row keeps the default (active). <see cref="Notify"/>: the
/// users told of the coupon by this save (F-08 decision 5).
/// </summary>
public sealed record SavedCoupon(Coupon Coupon, bool PrintsInactive, IReadOnlyList<CouponRecipient> Notify);

/// <summary>Dashboard <c>DELETE coupon/{id}</c>; false when the coupon was redeemed (decision 6).</summary>
public sealed record DestroyCoupon(long Id) : IRequest<bool>;

/// <summary>Client <c>GET coupons</c>: the usable coupons of today the caller may use (F-08; a guest: everyone's), 6 a page.</summary>
public sealed record ClientCoupons(int Page, long? UserId) : IRequest<CouponPage>;

/// <summary>
/// <c>CheckCouponIsValide</c>: the failing check's message key (the last failing check wins), else null.
/// </summary>
public sealed record CouponRefusal(Coupon Coupon, long? UserId) : IRequest<string?>;

/// <summary>origin/release <c>Api/Dashboard/Coupon/CouponController</c>, <c>Api/Client/Coupon/CouponController</c> and <c>CouponRequest</c> (S-042).</summary>
public sealed partial class CouponHandlers(IAppDb db, LaravelUploads uploads, IPublicDisk disk, TimeProvider clock) :
    IRequestHandler<DashboardCoupons, CouponPage>,
    IRequestHandler<FindCoupon, Coupon>,
    IRequestHandler<SaveCoupon, SavedCoupon?>,
    IRequestHandler<DestroyCoupon, bool>,
    IRequestHandler<ClientCoupons, CouponPage>,
    IRequestHandler<CouponRefusal, string?>,
    IRequestHandler<FindCouponAudience, CouponAudienceView>
{
    public const string ImageFolder = "coupons";

    public static readonly TimeZoneInfo Riyadh = TimeZoneInfo.FindSystemTimeZoneById("Asia/Riyadh");

    /// <summary>The columns Laravel declares NOT NULL: an update that nulls one fails (caught, 422).</summary>
    private static readonly string[] Required = ["code", "start_at", "end_at", "is_active", "discount_type", "discount_amount", "num_of_used"];

    public async ValueTask<CouponPage> Handle(DashboardCoupons request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var coupons = db.Coupons.AsNoTracking();
        if (PhpInput.Truthy(request.StartAt))
        {
            var (from, to) = Day(request.StartAt);
            coupons = coupons.Where(c => c.StartAt >= from && c.StartAt < to);
        }

        if (PhpInput.Truthy(request.EndAt))
        {
            var (from, to) = Day(request.EndAt);
            coupons = coupons.Where(c => c.EndAt >= from && c.EndAt < to);
        }

        if (PhpInput.Truthy(request.Code))
        {
            var pattern = "%" + PhpInput.Text(request.Code) + "%";
            coupons = coupons.Where(c => EF.Functions.Like(c.Code, pattern));
        }

        return await PageAsync(coupons.OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id), request.Page, 15, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<Coupon> Handle(FindCoupon request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await db.Coupons.AsNoTracking().FirstOrDefaultAsync(c => c.Id == request.Id, cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
    }

    public async ValueTask<SavedCoupon?> Handle(SaveCoupon request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = request.Id;
        var status = id is null ? "required" : "nullable";
        var now = TimeZoneInfo.ConvertTimeFromUtc(clock.GetUtcNow().UtcDateTime, Riyadh).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

        // CouponRequest::getValidatorInstance forces apply_coupon_on = all, so apply_ids is never required nor checked.
        var input = new OverlayValidationData(request.Input, new Dictionary<string, object?> { ["apply_coupon_on"] = "all" });
        await LaravelValidator.ValidateAsync(input,
            [
                new("image", "nullable|file"),
                new("code", $"{status}|string|unique:coupons,code,{id}"),
                new("start_at", id is null ? $"required|date|after:{now}" : "nullable|date"),
                new("end_at", $"{status}|date|after:start_at"),
                new("is_active", "nullable|in:0,1"),
                new("discount_type", $"{status}|in:value,percentage"),
                new("discount_amount", $"{status}|numeric"),
                new("max_discount", "nullable|numeric"),
                new("max_used_num", "nullable|numeric"),
                new("num_of_used", "nullable|numeric"),
                new("max_used_for_user", "nullable|numeric|max:" + PhpInput.Text(input.Value("max_used_num"))),
                new("apply_coupon_on", $"{status}|in:all,special_products,special_categories"),
                new("apply_ids", "array"),
                new("addtion_options", "nullable|in:free_shipping"),
                new("audience", "nullable|in:" + string.Join(',', CouponAudiences.All)),
                new("user_ids", "nullable|array|required_if:audience," + CouponAudiences.Users),
                new("user_ids.*", "required|integer|exists:users,id"),
                new("segments", "nullable|array|required_if:audience," + CouponAudiences.Segments),
                new("segments.*", "required|distinct|in:" + string.Join(',', CouponAudiences.SegmentKeys)),
            ],
            request.Locale, cancellationToken,
            unique: (_, value, _, ct) => db.Coupons.AllAsync(c => c.Code != PhpInput.Text(value) || c.Id == id, ct),
            exists: (_, value, _, ct) => db.Users.AnyAsync(u => u.Id == PhpInput.IntVal(value) && u.AccountType != AccountTypes.Staff, ct)).ConfigureAwait(false);

        Coupon coupon;
        if (id is null)
        {
            db.Coupons.Add(coupon = new Coupon());
        }
        else
        {
            coupon = await db.Coupons.FirstOrDefaultAsync(c => c.Id == id, cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
            if (Required.Any(key => input.Has(key) && input.Value(key) is null))
            {
                // $coupon->update() writes NULL into a NOT NULL column; the controller's catch answers 422.
                return null;
            }
        }

        var wasNotifiable = id is not null && Notifiable(coupon);
        Apply(coupon, input);
        var oldImage = coupon.ImageFile;
        if (input.Value("image") is UploadedFileContent { IsValid: true } image)
        {
            coupon.ImageFile = uploads.UploadImage(image, ImageFolder);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        if (oldImage is not null && oldImage != coupon.ImageFile)
        {
            disk.Delete($"images/{ImageFolder}/{oldImage}");
        }

        var notify = await TargetAsync(coupon, input, wasNotifiable, cancellationToken).ConfigureAwait(false);
        return new SavedCoupon(coupon, id is null && !input.Has("is_active"), notify);
    }

    public async ValueTask<bool> Handle(DestroyCoupon request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var coupon = await db.Coupons.FirstOrDefaultAsync(c => c.Id == request.Id, cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
        if (await db.CouponRedemptions.AnyAsync(r => r.CouponId == coupon.Id, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        await db.CouponTargets.Where(t => t.CouponId == coupon.Id).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        await db.CouponUsers.Where(u => u.CouponId == coupon.Id).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        await db.CouponSegments.Where(s => s.CouponId == coupon.Id).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        db.Coupons.Remove(coupon);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        if (coupon.ImageFile is { } image)
        {
            disk.Delete($"images/{ImageFolder}/{image}");
        }

        return true;
    }

    public async ValueTask<CouponPage> Handle(ClientCoupons request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // whereDate(start_at) <= today and whereDate(end_at) >= today, in Riyadh days; uses left (decision 4).
        var (today, tomorrow) = Day(TimeZoneInfo.ConvertTimeFromUtc(clock.GetUtcNow().UtcDateTime, Riyadh).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        var coupons = (await VisibleAsync(db.Coupons.AsNoTracking(), request.UserId, cancellationToken).ConfigureAwait(false))
            .Where(c => c.IsActive && c.MaxUsedNum != null && c.MaxUsedNum > c.NumOfUsed && c.StartAt < tomorrow && c.EndAt >= today)
            .OrderBy(c => c.Id);
        return await PageAsync(coupons, request.Page, 6, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<string?> Handle(CouponRefusal request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var coupon = request.Coupon;
        var now = clock.GetUtcNow().UtcDateTime;
        var userId = request.UserId;

        // A use is a checkout that redeemed the coupon (Laravel counted the user's orders with it).
        var used = await db.CouponRedemptions.CountAsync(r => r.CouponId == coupon.Id && r.UserId == userId, cancellationToken).ConfigureAwait(false);
        string? message = null;
        if (!coupon.IsActive)
        {
            message = "api.coupons.not_active";
        }

        // A null max_used_num compares as used up (null <= n), as in Laravel.
        if (coupon.MaxUsedNum.GetValueOrDefault() <= coupon.NumOfUsed)
        {
            message = "api.coupons.coupon_is_expired";
        }

        if (coupon.MaxUsedForUser is { } perUser && perUser <= used)
        {
            message = "api.coupons.You_have_exceeded_number_of_times_you_used_coupon";
        }

        // Laravel's columns are NOT NULL; a coupon without dates (seeded only) is out of its window.
        if (!(coupon.StartAt.GetValueOrDefault(DateTime.MaxValue) < now && coupon.EndAt.GetValueOrDefault() > now))
        {
            message = "api.coupons.expired_date";
        }

        // F-08 decision 3: a targeted coupon outside its audience is refused whatever else is true (the last check wins).
        if (coupon.Audience != CouponAudiences.Everyone
            && !await (await VisibleAsync(db.Coupons.Where(c => c.Id == coupon.Id), userId, cancellationToken).ConfigureAwait(false)).AnyAsync(cancellationToken).ConfigureAwait(false))
        {
            message = "api.coupons.not_eligible";
        }

        return message;
    }

    /// <summary>The validated fields present in the request; apply_coupon_on is always all.</summary>
    private static void Apply(Coupon coupon, OverlayValidationData input)
    {
        void Set(string key, Action<object?> apply)
        {
            if (input.Has(key))
            {
                apply(input.Value(key));
            }
        }

        Set("code", v => coupon.Code = PhpInput.Text(v));
        Set("start_at", v => coupon.StartAt = Utc(v));
        Set("end_at", v => coupon.EndAt = Utc(v));

        // A store with is_active or num_of_used null keeps the column default (decision 5; Laravel inserted NULL, a 500).
        Set("is_active", v => coupon.IsActive = v is null || PhpInput.Text(v) == "1");
        Set("discount_type", v => coupon.DiscountType = PhpInput.Text(v));
        Set("discount_amount", v => coupon.DiscountAmount = (decimal)PhpInput.Number(v));
        Set("max_discount", v => coupon.MaxDiscount = v is null ? null : (decimal)PhpInput.Number(v));
        Set("max_used_num", v => coupon.MaxUsedNum = Whole(v));
        Set("num_of_used", v => coupon.NumOfUsed = Whole(v).GetValueOrDefault());
        Set("max_used_for_user", v => coupon.MaxUsedForUser = Whole(v));
        Set("addtion_options", v => coupon.AdditionOptions = v is null ? null : PhpInput.Text(v));
        coupon.ApplyCouponOn = "all";
    }

    /// <summary>A Riyadh wall-clock date as UTC; validation passed (`date`) and a null fails the update before this runs.</summary>
    private static DateTime Utc(object? value) => TimeZoneInfo.ConvertTimeToUtc(LaravelValidator.LaravelDate(value)!.Value, Riyadh);

    /// <summary>A numeric value stored in an int column (MySQL rounds half away from zero).</summary>
    private static int? Whole(object? value) => value is null ? null : (int)Math.Round(PhpInput.Number(value), MidpointRounding.AwayFromZero);

    /// <summary>
    /// <c>whereDate(column, value)</c>: the UTC range of that Riyadh day; a value MySQL cannot read as a date matches nothing.
    /// </summary>
    private static (DateTime From, DateTime To) Day(object? value)
    {
        if (LaravelValidator.LaravelDate(value) is not { } date)
        {
            return (DateTime.MaxValue, DateTime.MinValue);
        }

        var from = TimeZoneInfo.ConvertTimeToUtc(date.Date, Riyadh);
        return (from, from.AddDays(1));
    }

    private static async Task<CouponPage> PageAsync(IQueryable<Coupon> coupons, int page, int perPage, CancellationToken cancellationToken)
    {
        var total = await coupons.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var items = await coupons.Skip((page - 1) * perPage).Take(perPage).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new CouponPage(items, total, perPage, page);
    }
}
