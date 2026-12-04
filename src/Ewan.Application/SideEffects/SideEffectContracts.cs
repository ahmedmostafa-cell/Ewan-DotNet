namespace Ewan.Application.SideEffects;

/// <summary>origin/release <c>pushFcmNotes($fcmData, $userIds)</c> — every push in Ewan goes through it (design S-012).</summary>
public interface IPushNotifier
{
    /// <summary>Successful sends across the users' Android then iOS device tokens; null for Laravel's "No Users".</summary>
    Task<int?> PushAsync(string? title, string? body, IReadOnlyCollection<ulong> userIds, CancellationToken cancellationToken);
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
