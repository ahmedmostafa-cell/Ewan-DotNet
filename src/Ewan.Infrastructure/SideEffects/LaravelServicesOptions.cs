namespace Ewan.Infrastructure.SideEffects;

/// <summary>Outbound-service settings mirroring Laravel's env (never committed; test values only in the harness).</summary>
public sealed class LaravelServicesOptions
{
    /// <summary><c>FIREBASE_CREDENTIALS</c>: base64 of the Google service-account JSON.</summary>
    public string FirebaseCredentials { get; set; } = "";

    /// <summary>Hard-coded in origin/release <c>send()</c> (project ewanapp-119ff).</summary>
    public string FcmUrl { get; set; } = "https://fcm.googleapis.com/v1/projects/ewanapp-119ff/messages:send";

    public string OAuthUrl { get; set; } = "https://oauth2.googleapis.com/token";

    /// <summary><c>SMS_API_URL</c> (Laravel default https://api.oursms.com/api-a/msgs).</summary>
    public string SmsApiUrl { get; set; } = "https://api.oursms.com/api-a/msgs";

    /// <summary><c>SMS_TOKEN</c>. Laravel falls back to a token in its source when unset; .NET requires it (S-013/S-015 check).</summary>
    public string SmsToken { get; set; } = "";

    /// <summary><c>SMS_SRC</c> (Laravel default "Ewan-Q").</summary>
    public string SmsSource { get; set; } = "Ewan-Q";

    public const string HttpClientName = "ewan-side-effects";
}
