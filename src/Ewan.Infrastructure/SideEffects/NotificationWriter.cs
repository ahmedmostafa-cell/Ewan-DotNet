using Ewan.Application.SideEffects;
using Ewan.Domain.Model;
using Ewan.Infrastructure.Data;

namespace Ewan.Infrastructure.SideEffects;

/// <summary>
/// Laravel's DatabaseChannel row on the new schema: a v4 uuid, the notification class, the user, the
/// <c>toDatabase()</c> JSON, unread; created/updated are stamped (UTC) by the timestamp interceptor.
/// </summary>
public sealed class NotificationWriter(AppDbContext db) : INotificationWriter
{
    public async Task WriteAsync(string notificationType, ulong userId, string dataJson, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notificationType);
        ArgumentNullException.ThrowIfNull(dataJson);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(userId, (ulong)long.MaxValue);
        db.Notifications.Add(new Notification { Uuid = Guid.NewGuid(), UserId = (long)userId, Type = notificationType, Data = dataJson });
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
