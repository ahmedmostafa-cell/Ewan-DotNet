# Deep review: S-052 dashboard notifications (self-review, loop policy)

Scope read: `DashboardNotificationFeatures.cs`, `DashboardNotificationEndpoints.cs`, `NotificationEndpoints.cs` (dashboard resource variant), `ClientOrderEndpoints.cs` / `WalletEndpoints.cs` (shared `StaffSender`), `Program.cs`, `DashboardNotificationEndpointTests.cs`, golden scenario `S-052/dashboard-notifications`, `matrix.json` rows. Laravel: dashboard `NotificationController`, `NotificationRequest`, `NotificationResource`.

| # | Severity | Finding | Resolution |
|---|---|---|---|
| 1 | HIGH | Laravel's `read_notification` binds any notification id: a staff member can mark any client's or provider's notification read. | Decision 3: staff-only lookup, 404 otherwise (red demo R1). |
| 2 | MEDIUM | The staff `sender_data` JSON was built inline in checkout and withdrawals; a third copy was needed here. | Extracted `ClientOrderEndpoints.StaffSender` (one declaration); both earlier sites call it. |
| 3 | MEDIUM | Broadcast test failed with a 500: seeded accounts have device tokens and the real FCM notifier has no credentials in tests. | Test removes devices first (as the other notification tests); production behaviour unchanged. |
| 4 | LOW | `json_decode` of a non-string `sender_data` raises a PHP TypeError (500); here it decodes to null. Our writers always store a string. | Accepted; noted. |
| 5 | INFO | `read_notification` keeps the first read time (Laravel overwrote it; never printed). | Decision 3. |

Red demos R1–R6 (`evidence/red/`): each mutation fails its target test; sources restored and rebuilt.
