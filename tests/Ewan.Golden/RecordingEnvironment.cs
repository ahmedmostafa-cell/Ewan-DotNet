namespace Ewan.Golden;

/// <summary>
/// Fixed, test-only values shared by the recorder (Laravel) and the replay (.NET) so their outputs are comparable.
/// None of these is a production credential.
/// </summary>
public static class RecordingEnvironment
{
    public const string AppUrl = "http://ewan.test";
    public const string Host = "ewan.test";

    /// <summary>Test-only JWT secret; both runtimes sign with it so tokens validate across them (design D10).</summary>
    public const string JwtSecret = "golden-recording-only-jwt-secret-0123456789abcdef";

    /// <summary>Test-only Laravel application key (base64, 32 bytes).</summary>
    public const string LaravelAppKey = "base64:Z29sZGVuLXJlY29yZGluZy1vbmx5LWFwcC1rZXkhISE=";

    public const string CaptureImage = "mendhak/http-https-echo:37";

    public static readonly string[] CapturedHosts = ["fcm.googleapis.com", "oauth2.googleapis.com", "api.oursms.com"];

    public const string MySqlImage = "mysql:8.0";
    public const string RedisImage = "redis:7-alpine";

    /// <summary>OurSMS endpoint as recorded (plain HTTP to the capture host; production is https) and a test-only token.</summary>
    public const string SmsApiUrl = "http://api.oursms.com/api-a/msgs";

    public const string SmsToken = "golden-recording-only-sms-token";
}
