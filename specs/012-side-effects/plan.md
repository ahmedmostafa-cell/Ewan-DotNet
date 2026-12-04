# Plan: S-012
## Clarifications (loop-answered)
- Q: Why had no side effect ever been captured? → A: Testcontainers returns logs with timestamp prefixes; the drain kept only lines starting with `{`. Fixed (`timestampsEnabled: false`, plus a settle-poll so a step's calls land in that step). No earlier golden had lost data (all re-recorded, none changed).
- Q: OAuth in recordings? → A: the capture's TLS certificate is untrusted, so Laravel's `getToken()` fails at transport (bearer empty) and never reaches the log; FCM skips verification and is logged. The .NET replay capture mirrors this (OAuth throws as a transport failure), so side effects compare business calls only.
- Q: SMS in recordings? → A: Guzzle verifies TLS, so the recorder sends OurSMS to the capture over plain HTTP with a test-only token (`RecordingEnvironment.SmsApiUrl/SmsToken`).
- Q: UUID-keyed inserts (notifications) made goldens unstable? → A: DbDiffer orders added UUID-keyed rows by content — recordings now identical.
## Accepted / deferred
- **SMS_TOKEN**: Laravel falls back to a credential in its source when the env is unset; .NET requires configuration. S-015 confirms production sets SMS_TOKEN; the owner should rotate the token that is in the source (design S-015 row updated).
- **PHP json_encode in Application**: notification `data` needs `PhpJson`, which lives in API. The first notifying route story moves `PhpMap`/`PhpJson`/`Php` to Application (design note); until then `INotificationWriter` takes the encoded JSON.
- OAuth token per send (Laravel's behaviour) — not cached.
## Structure
Application/SideEffects contracts; Infrastructure/SideEffects `{FcmPushNotifier, OurSmsSender, LaravelSettings, NotificationWriter, LaravelServicesOptions}` (Dapper, IHttpClientFactory); Ewan.Golden `SideEffectCapture`; DotNetTarget capture + Laravel:* settings; recorder SMS env + capture drain fix; goldens S-026 forgot-sms, S-052 store-push-all.
