using Ewan.Application.Errors;
using Ewan.Application.Features.Common;
using Ewan.Application.Persistence;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Notifications;

/// <summary><c>GET dashboard/notifications</c>: the staff member's own, <c>type</c> read / unread (other values: all), newest first, 20 a page.</summary>
public sealed record ListStaffNotifications(long UserId, string? Type, int Page) : IRequest<NotificationPage>;

/// <summary><c>GET dashboard/unread-notification-count</c>.</summary>
public sealed record CountStaffUnread(long UserId) : IRequest<int>;

/// <summary><c>POST dashboard/notifications</c>: validates, then picks the recipients (decision 2).</summary>
public sealed record PickBroadcastRecipients(IValidationData Body, string Locale) : IRequest<BroadcastRecipients>;

/// <summary>The recipients (live users, ascending id) and the text sent.</summary>
public sealed record BroadcastRecipients(IReadOnlyList<long> UserIds, string Title, string Body);

/// <summary>
/// <c>GET|DELETE dashboard/notifications/{id}</c> and <c>POST dashboard/{id}/read_notification</c>: one of the caller's own
/// notifications by its UUID (else 404; S-052 decision 3 took any staff account's, Q-02 / QC F311 the caller's only, as
/// FE-28 describes); <see cref="Delete"/> removes it, otherwise it is marked read.
/// </summary>
public sealed record TouchStaffNotification(string Id, long UserId, bool Delete) : IRequest<Notification>;

/// <summary>S-052: the dashboard's notifications.</summary>
public sealed class DashboardNotificationHandlers(IAppDb db, TimeProvider clock) :
    IRequestHandler<ListStaffNotifications, NotificationPage>,
    IRequestHandler<CountStaffUnread, int>,
    IRequestHandler<PickBroadcastRecipients, BroadcastRecipients>,
    IRequestHandler<TouchStaffNotification, Notification>
{
    public async ValueTask<NotificationPage> Handle(ListStaffNotifications request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var userId = request.UserId;
        var own = db.Notifications.AsNoTracking().Where(n => n.UserId == userId);
        own = request.Type switch
        {
            "read" => own.Where(n => n.ReadAt != null),
            "unread" => own.Where(n => n.ReadAt == null),
            _ => own,
        };
        var total = await own.CountAsync(cancellationToken).ConfigureAwait(false);
        var rows = await own.OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id).Skip((request.Page - 1) * NotificationHandlers.PerPage)
            .Take(NotificationHandlers.PerPage).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new NotificationPage(rows, total, request.Page);
    }

    public async ValueTask<int> Handle(CountStaffUnread request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var userId = request.UserId;
        return await db.Notifications.CountAsync(n => n.UserId == userId && n.ReadAt == null, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<BroadcastRecipients> Handle(PickBroadcastRecipients request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var body = request.Body;

        // `exists` reads the table directly: a soft-deleted user passes validation and is then skipped, as Eloquent's whereIn.
        await LaravelValidator.ValidateAsync(body,
            [
                new("type", "required|in:all,client,provider,user"), new("user_ids", "nullable|array|required_if:type,user"), new("user_ids.*", "nullable|exists:users,id"),
                new("title", "required|string|between:3,200"), new("body", "required|string|between:3,10000"),
            ], request.Locale, cancellationToken,
            exists: (_, value, _, ct) => db.Users.IgnoreQueryFilters().AnyAsync(u => u.Id == PhpInput.IntVal(value), ct)).ConfigureAwait(false);

        var users = db.Users.AsNoTracking();
        users = PhpInput.Text(body.Value("type")) switch
        {
            "all" => users.Where(u => u.AccountType != AccountTypes.Staff),
            "client" => users.Where(u => u.AccountType == AccountTypes.Client),
            "provider" => users.Where(u => u.AccountType == AccountTypes.Provider),
            _ => ChosenUsers(users, body),
        };
        var ids = await users.OrderBy(u => u.Id).Select(u => u.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new BroadcastRecipients(ids, PhpInput.Text(body.Value("title")), PhpInput.Text(body.Value("body")));
    }

    public async ValueTask<Notification> Handle(TouchStaffNotification request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var key = Guid.TryParseExact(request.Id, "D", out var uuid) ? uuid : Guid.Empty;
        var userId = request.UserId;
        var notification = await db.Notifications.FirstOrDefaultAsync(n => n.Uuid == key && key != Guid.Empty && n.UserId == userId, cancellationToken)
            .ConfigureAwait(false) ?? throw new ModelNotFoundException();
        if (request.Delete)
        {
            db.Notifications.Remove(notification);
        }
        else
        {
            notification.ReadAt ??= clock.GetUtcNow().UtcDateTime;
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return notification;
    }

    /// <summary><c>User::whereIn('id', $request-&gt;user_ids)</c>: the listed ids (validated as an array of existing ids).</summary>
    private static IQueryable<User> ChosenUsers(IQueryable<User> users, IValidationData body)
    {
        var ids = body.Expand("user_ids.*").Select(path => PhpInput.IntVal(body.Value(path))).ToList();
        return users.Where(u => ids.Contains(u.Id));
    }
}
