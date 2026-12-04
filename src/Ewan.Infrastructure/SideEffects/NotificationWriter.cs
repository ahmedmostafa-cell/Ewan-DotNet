using Dapper;
using Ewan.Application.Persistence;
using Ewan.Application.SideEffects;

namespace Ewan.Infrastructure.SideEffects;

/// <summary>
/// Laravel's DatabaseChannel row: uuid v4 id, the notification class, <c>App\Models\User</c>, the user id, the
/// <c>toDatabase()</c> JSON, unread, created/updated now in the app timezone (Asia/Riyadh).
/// </summary>
public sealed class NotificationWriter(IEwanConnectionFactory connections, TimeProvider clock) : INotificationWriter
{
    internal const string Sql = "insert into `notifications` (`id`, `type`, `notifiable_type`, `notifiable_id`, `data`, `read_at`, `created_at`, `updated_at`) values (@Id, @Type, @NotifiableType, @NotifiableId, @Data, null, @Now, @Now)";

    private static readonly TimeZoneInfo Riyadh = TimeZoneInfo.FindSystemTimeZoneById("Asia/Riyadh");

    public async Task WriteAsync(string notificationType, ulong userId, string dataJson, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notificationType);
        ArgumentNullException.ThrowIfNull(dataJson);
        var now = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Riyadh).DateTime;
        now = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond));
        await using var connection = await connections.OpenAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(Sql, new
        {
            Id = Guid.NewGuid().ToString("D"),
            Type = notificationType,
            NotifiableType = @"App\Models\User",
            NotifiableId = userId,
            Data = dataJson,
            Now = now,
        }, cancellationToken: cancellationToken)).ConfigureAwait(false);
    }
}
