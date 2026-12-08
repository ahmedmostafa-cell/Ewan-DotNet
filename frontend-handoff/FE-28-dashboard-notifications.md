# FE-28 — Dashboard notifications (S-052)

Routes unchanged: `GET dashboard/notifications` (`type` read | unread, `page`; 20 a page, `unread_count` = unread on the page), `GET dashboard/unread-notification-count`, `POST dashboard/notifications` (broadcast: `type` all | client | provider | user, `user_ids[]`, `title`, `body`), `GET|DELETE dashboard/notifications/{id}`, `POST dashboard/{id}/read_notification`. Shapes and messages unchanged.

What changes:
1. `POST dashboard/{id}/read_notification` and show/delete accept only notifications that belong to a staff account; any other id answers 404 (before, any notification in the system could be marked read). The admin panel only sends its own notifications, so no change is needed.
