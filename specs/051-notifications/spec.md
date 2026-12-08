# Feature Specification: S-051 — client and provider notifications

**Story:** S-051 · **Branch:** `p35-notifications` (stacked on S-050) · **Scope:** extend-only (R-01 `notifications` exists; no migration)

## Ground check (exists vs missing)
- Exists: R-01 `notifications` (`uuid`, `user_id`, `type`, `data` JSON, `read_at`), `INotificationWriter` (S-012) and every writer since (orders, returns, verification, withdrawals), `RequestInputReader.JsonColumn` (json_decode assoc), `LaravelDates.DiffForHumans|Format|ToJson`, translation `api.messages.deleted_successfully`.
- Missing: the 9 routes.

Laravel (origin/release): `routes/api/client.php:74-77`, `routes/api/provider.php:86-88`; `Api/Client|Provider/Notification/NotificationController` (identical; the client adds `getUnreadNotificationsCount`); `Resources/Api/Client|Provider/Notification/NotificationResource` (identical). `HasDatabaseNotifications::notifications()` = newest first (`latest()`); keys are UUIDs. Frontends (`feature/ui-unified-shell`): the provider panel's notification list/badge; the Flutter app's notifications screen (list, unread badge, delete, delete all).

## Clarifications (self-answered, loop policy — owner may revisit)
- **Decision 1 (reproduced):** list = the token user's notifications newest first (`created_at`, then id), 20 a page with `links`/`meta`; **after** taking the page, every notification of the user gets `read_at = now` (read ones too, as Laravel's mass update) — the page itself shows the old values.
- **Decision 2 (reproduced):** resource = `id` (UUID), `created_time` (`diffForHumans`, request locale), `created_at` (`d/m/Y`, Riyadh), `read_at` (Carbon JSON or null), `is_readed`, then the stored data (keys already printed win). When the data holds array `title` **and** `body`, they become the request locale's text and `order_id` = `notify_id` when truthy, else null (an existing `order_id` key is replaced in place). A title/body array without the request locale fails (500), as PHP's undefined key.
- **Decision 3 (reproduced):** show/delete look the notification up among the user's own by its UUID text (canonical `8-4-4-4-12` form; anything else, or another user's, is 404); show marks an unread one read and prints it read. Delete answers `{data null, status, message deleted_successfully}`, delete-all `{status, message, data null}`.
- **Decision 4 (reproduced):** the unread count is client-only; `GET provider/notifications/unread_notifications_count` is the show route (404). No user-type check on these routes (Laravel has none): any token sees its own notifications on either side.

## Requirements
- FR-1 the 9 routes with Laravel's URIs, shapes and messages.
- FR-2 golden from Laravel (notifications created by recorded Laravel actions: an order cancellation and a status change) replays; integration tests cover every branch; 100% line + branch.
