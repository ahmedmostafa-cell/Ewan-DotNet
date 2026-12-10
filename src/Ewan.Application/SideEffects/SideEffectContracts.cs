namespace Ewan.Application.SideEffects;

/// <summary>origin/release <c>pushFcmNotes($fcmData, $userIds)</c> — every push in Ewan goes through it (design S-012).</summary>
public interface IPushNotifier
{
    /// <summary>
    /// Successful sends across the users' Android then iOS device tokens; null for Laravel's "No Users". Q-06 (QC F119):
    /// <paramref name="data"/> (the notification's <c>notify_*</c> keys, see <see cref="PushData"/>) travels in the message's
    /// <c>data</c>; Laravel built it in <c>toFcm</c> but sent only <c>click_action</c>, so the app could not tell an order push.
    /// </summary>
    Task<int?> PushAsync(string? title, string? body, IReadOnlyCollection<ulong> userIds, IReadOnlyDictionary<string, string>? data, CancellationToken cancellationToken);
}

/// <summary>Q-06 (QC F119): a push's <c>data</c> keys, the same values as the database notification's (FCM data values are strings).</summary>
public static class PushData
{
    public static IReadOnlyDictionary<string, string> Of(string type, string? status = null, long? id = null)
    {
        var data = new Dictionary<string, string>(StringComparer.Ordinal) { ["notify_type"] = type };
        if (status is not null)
        {
            data["notify_status"] = status;
        }

        if (id is { } value)
        {
            data["notify_id"] = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        return data;
    }
}

/// <summary>origin/release <c>send_sms($mobile, $msg)</c> through OurSMS (Saudi numbers: dests = "966" + mobile).</summary>
public interface ISmsSender
{
    /// <summary>Throws as Guzzle does on non-2xx (and as PHP does on a non-200 2xx); returns Laravel's success array otherwise.</summary>
    Task<(bool Success, string Message)> SendAsync(string mobile, string message, CancellationToken cancellationToken);
}

/// <summary>origin/release <c>setting($attr)</c> over the <c>settings</c> table.</summary>
public interface ISettings
{
    /// <summary>
    /// The value as Laravel returns it: the stored string; <c>false</c> when the key is absent; <c>project_name</c>
    /// defaults to "Alamyia"; <c>logo</c> is a URL (stored file or the dashboard asset on <paramref name="requestRoot"/>);
    /// <c>phone</c> is the first entry of the <c>phones</c> JSON array and <c>phones</c> its comma-joined entries (null when empty).
    /// </summary>
    Task<object?> GetAsync(string key, string requestRoot, CancellationToken cancellationToken);
}

/// <summary>Laravel's database notification channel: one <c>notifications</c> row per notifiable user.</summary>
public interface INotificationWriter
{
    /// <summary><paramref name="dataJson"/> is the notification's <c>toDatabase()</c> array, PHP-json-encoded by the caller.</summary>
    Task WriteAsync(string notificationType, ulong userId, string dataJson, CancellationToken cancellationToken);
}
