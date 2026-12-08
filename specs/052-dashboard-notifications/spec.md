# Feature Specification: S-052 — dashboard notifications

**Story:** S-052 · **Branch:** `p36-dashboard-notifications` (stacked on S-051) · **Scope:** extend-only (no migration)

## Ground check (exists vs missing)
- Exists: R-01 `notifications`, `INotificationWriter`, `IPushNotifier` (S-012), the S-051 notification resource, staff `ManagementNotification` writers (checkout, withdrawals), permissions (`notifications.store`; the reads are staff-only), translations `dashboard.messages.send_successfully|delete_successfully`.
- Missing: the 6 routes; a shared builder for the staff `sender_data` JSON (written out twice so far).

Laravel (origin/release): `routes/api/dashboard.php:54-57`; `Api/Dashboard/Notification/NotificationController@index|unreadNotificationCount|store|show|destroy|readNotification`; `Requests/Api/Dashboard/Notification/NotificationRequest`; `Resources/Api/Dashboard/Notification/NotificationResource`. Frontend (`feature/ui-unified-shell`): Ewan-Vue-Admin top-bar `NotificationsCard.vue` (list, unread badge, read on open), the broadcast form (`type`, `user_ids[]`, `title`, `body`).

## Clarifications (self-answered, loop policy — owner may revisit)
- **Decision 1 (reproduced):** list = the staff member's own notifications, `type=read` / `unread` filters (any other value: all), newest first, 20 a page; `unread_count` is the number of unread notifications **on the page** (Laravel counts the paginated collection). Listing marks nothing read. Unread count answers `{status, data: {unread}, messages: ""}`.
- **Decision 2 (reproduced):** broadcast: `type` all (every non-staff user) / client / provider / user (`user_ids`, each existing — a soft-deleted id passes validation and is skipped); a `ManagementNotification` per recipient with `sender_data` = the staff member as a JSON string (selected columns + appends), `notify_type` management, `title`/`body` with the same text in `en` and `ar`; one push; `{status, data null, messages send_successfully}`.
- **Decision 3 (security, class 1):** show / delete find a notification of **any staff account** by UUID (Laravel's `whereHasMorph` on admins), else 404. Laravel's `read_notification` bound **any** notification (a staff member could mark a client's or provider's notification read); here it uses the same staff-only lookup (404 otherwise). It keeps the first read time (Laravel overwrote it; not printed).
- **Decision 4 (reproduced):** the dashboard resource is the client one with `sender_data` decoded (JSON) instead of `order_id`; `null` when the data has no sender.

## Requirements
- FR-1 the 6 routes with Laravel's URIs, permissions, shapes and messages.
- FR-2 golden from Laravel replays; integration tests cover every branch; 100% line + branch.
