using Ewan.Application.Features.Auth;
using Ewan.Application.Features.Common;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Coupons;

/// <summary>F-08: who a coupon is for — everyone, chosen users or segments (exactly one; R-01 §7.10).</summary>
public static class CouponAudiences
{
    public const string Everyone = "everyone";
    public const string Users = "users";
    public const string Segments = "segments";

    public static readonly string[] All = [Everyone, Users, Segments];

    /// <summary>new_customers: clients without a delivered or finished order; clients; providers (decision 2).</summary>
    public static readonly string[] SegmentKeys = ["new_customers", "clients", "providers"];
}

/// <summary>A user told of a targeted coupon, in the user's language.</summary>
public sealed record CouponRecipient(long UserId, string Locale);

/// <summary>Dashboard <c>GET coupon/{id}</c> and saves: the coupon's audience (F-08 decision 6, additive).</summary>
public sealed record FindCouponAudience(long Id) : IRequest<CouponAudienceView>;

public sealed record CouponAudienceView(string Audience, IReadOnlyList<long> UserIds, IReadOnlyList<string> Segments);

/// <summary>F-08: targeting — one membership rule used by the check (cart and checkout), the client list and the notices.</summary>
public sealed partial class CouponHandlers
{
    private static readonly string[] Completed = ["delivered", "finished"];

    public async ValueTask<CouponAudienceView> Handle(FindCouponAudience request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = request.Id;
        var audience = await db.Coupons.Where(c => c.Id == id).Select(c => c.Audience).SingleAsync(cancellationToken).ConfigureAwait(false);
        var users = await db.CouponUsers.Where(u => u.CouponId == id).OrderBy(u => u.UserId).Select(u => u.UserId).ToListAsync(cancellationToken).ConfigureAwait(false);
        var segments = await db.CouponSegments.Where(s => s.CouponId == id).Select(s => s.Segment).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new CouponAudienceView(audience, users, CouponAudiences.SegmentKeys.Where(segments.Contains).ToList());
    }

    /// <summary>The members of a segment (live, non-staff accounts).</summary>
    private IQueryable<User> Members(string segment) => segment switch
    {
        "clients" => db.Users.Where(u => u.AccountType == AccountTypes.Client),
        "providers" => db.Users.Where(u => u.AccountType == AccountTypes.Provider),
        _ => db.Users.Where(u => u.AccountType == AccountTypes.Client && !db.Orders.Any(o => o.UserId == u.Id && Completed.Contains(o.Status))),
    };

    /// <summary>The coupons <paramref name="userId"/> may use: everyone's, those naming the user, those of the user's segments.</summary>
    private async Task<IQueryable<Coupon>> VisibleAsync(IQueryable<Coupon> coupons, long? userId, CancellationToken cancellationToken)
    {
        var mine = new List<string>();
        foreach (var segment in CouponAudiences.SegmentKeys)
        {
            if (await Members(segment).AnyAsync(u => u.Id == userId, cancellationToken).ConfigureAwait(false))
            {
                mine.Add(segment);
            }
        }

        return coupons.Where(c => c.Audience == CouponAudiences.Everyone
            || (c.Audience == CouponAudiences.Users && db.CouponUsers.Any(u => u.CouponId == c.Id && u.UserId == userId))
            || (c.Audience == CouponAudiences.Segments && db.CouponSegments.Any(s => s.CouponId == c.Id && mine.Contains(s.Segment))));
    }

    /// <summary>A coupon worth telling users about: active and not yet ended.</summary>
    private bool Notifiable(Coupon coupon) => coupon.IsActive && coupon.EndAt.GetValueOrDefault() > clock.GetUtcNow().UtcDateTime;

    /// <summary>
    /// Stores the audience when <c>audience</c> is sent (decision 4), then picks whom to tell (decision 5): chosen users not yet
    /// told, and the members of segments just added — or of all its segments when the coupon has just become worth telling.
    /// </summary>
    private async Task<IReadOnlyList<CouponRecipient>> TargetAsync(Coupon coupon, OverlayValidationData input, bool wasNotifiable, CancellationToken cancellationToken)
    {
        var id = coupon.Id;
        var current = await db.CouponSegments.Where(s => s.CouponId == id).ToListAsync(cancellationToken).ConfigureAwait(false);
        var added = new List<string>();
        if (input.Value("audience") is { } sent)
        {
            var audience = PhpInput.Text(sent);
            coupon.Audience = audience;
            var users = audience == CouponAudiences.Users ? input.Expand("user_ids.*").Select(path => PhpInput.IntVal(input.Value(path))).Distinct().ToList() : [];
            var segments = audience == CouponAudiences.Segments ? input.Expand("segments.*").Select(path => PhpInput.Text(input.Value(path))).ToList() : [];

            await db.CouponUsers.Where(u => u.CouponId == id && !users.Contains(u.UserId)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            var kept = await db.CouponUsers.Where(u => u.CouponId == id).Select(u => u.UserId).ToListAsync(cancellationToken).ConfigureAwait(false);
            db.CouponUsers.AddRange(users.Except(kept).Select(user => new CouponUser { CouponId = id, UserId = user }));

            db.CouponSegments.RemoveRange(current.Where(s => !segments.Contains(s.Segment)));
            added = segments.Except(current.Select(s => s.Segment)).ToList();
            db.CouponSegments.AddRange(added.Select(segment => new CouponSegment { CouponId = id, Segment = segment }));
            current = [.. current.Where(s => segments.Contains(s.Segment)), .. added.Select(segment => new CouponSegment { Segment = segment })];
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        if (!Notifiable(coupon))
        {
            return [];
        }

        var told = wasNotifiable ? added : current.Select(s => s.Segment).ToList();
        var now = clock.GetUtcNow().UtcDateTime;
        var chosen = await db.CouponUsers.Where(u => u.CouponId == id && u.NotifiedAt == null).ToListAsync(cancellationToken).ConfigureAwait(false);
        chosen.ForEach(u => u.NotifiedAt = now);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var chosenIds = chosen.Select(u => u.UserId).ToList();
        var ids = db.Users.Where(u => chosenIds.Contains(u.Id)).Select(u => u.Id);
        foreach (var segment in told)
        {
            ids = ids.Union(Members(segment).Select(u => u.Id));
        }

        return await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).OrderBy(u => u.Id).Select(u => new CouponRecipient(u.Id, u.Locale))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }
}
