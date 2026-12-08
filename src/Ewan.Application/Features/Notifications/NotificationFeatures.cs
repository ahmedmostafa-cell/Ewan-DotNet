using Ewan.Application.Errors;
using Ewan.Application.Persistence;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Notifications;

/// <summary><c>GET client|provider/notifications</c>: the user's notifications newest first, 20 a page; afterwards every one is marked read.</summary>
public sealed record ListNotifications(long UserId, int Page) : IRequest<NotificationPage>;

/// <summary>One page as it was before the read mark, and the total.</summary>
public sealed record NotificationPage(IReadOnlyList<Notification> Items, int Total, int Page);

/// <summary><c>GET client/notifications/unread_notifications_count</c>.</summary>
public sealed record CountUnreadNotifications(long UserId) : IRequest<int>;

/// <summary><c>GET client|provider/notifications/{id}</c>: an own notification by its UUID (else 404), marked read.</summary>
public sealed record ShowNotification(long UserId, string Id) : IRequest<Notification>;

/// <summary><c>DELETE client|provider/notifications/{id}</c>: an own notification by its UUID (else 404).</summary>
public sealed record DeleteNotification(long UserId, string Id) : IRequest<Unit>;

/// <summary><c>DELETE client|provider/delete_all_notifications</c>.</summary>
public sealed record DeleteAllNotifications(long UserId) : IRequest<Unit>;

/// <summary>S-051: the database notifications of the token user (Laravel's <c>notifications()</c> relation: newest first).</summary>
public sealed class NotificationHandlers(IAppDb db, TimeProvider clock) :
    IRequestHandler<ListNotifications, NotificationPage>,
    IRequestHandler<CountUnreadNotifications, int>,
    IRequestHandler<ShowNotification, Notification>,
    IRequestHandler<DeleteNotification, Unit>,
    IRequestHandler<DeleteAllNotifications, Unit>
{
    public const int PerPage = 20;

    public async ValueTask<NotificationPage> Handle(ListNotifications request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var userId = request.UserId;
        var own = db.Notifications.AsNoTracking().Where(n => n.UserId == userId);
        var total = await own.CountAsync(cancellationToken).ConfigureAwait(false);
        var rows = await own.OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id).Skip((request.Page - 1) * PerPage).Take(PerPage)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        // Laravel pages first, then sets read_at = now() on all the user's notifications (read ones included); the page shows the old values.
        var now = clock.GetUtcNow().UtcDateTime;
        await db.Notifications.Where(n => n.UserId == userId).ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, now), cancellationToken).ConfigureAwait(false);
        return new NotificationPage(rows, total, request.Page);
    }

    public async ValueTask<int> Handle(CountUnreadNotifications request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var userId = request.UserId;
        return await db.Notifications.CountAsync(n => n.UserId == userId && n.ReadAt == null, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<Notification> Handle(ShowNotification request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var notification = await OwnAsync(request.UserId, request.Id, cancellationToken).ConfigureAwait(false);
        if (notification.ReadAt is null)
        {
            notification.ReadAt = clock.GetUtcNow().UtcDateTime;
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return notification;
    }

    public async ValueTask<Unit> Handle(DeleteNotification request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        db.Notifications.Remove(await OwnAsync(request.UserId, request.Id, cancellationToken).ConfigureAwait(false));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }

    public async ValueTask<Unit> Handle(DeleteAllNotifications request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var userId = request.UserId;
        await db.Notifications.Where(n => n.UserId == userId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }

    /// <summary><c>notifications()-&gt;findOrFail($id)</c>: the key is the UUID text (any other text matches nothing).</summary>
    private async Task<Notification> OwnAsync(long userId, string id, CancellationToken cancellationToken)
    {
        var key = Guid.TryParseExact(id, "D", out var uuid) ? uuid : Guid.Empty;
        return await db.Notifications.FirstOrDefaultAsync(n => n.UserId == userId && n.Uuid == key && key != Guid.Empty, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
    }
}
