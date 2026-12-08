# FE-27 — Client and provider notifications (S-051)

Routes unchanged: `GET client|provider/notifications` (20 a page), `GET client/notifications/unread_notifications_count`, `GET client|provider/notifications/{id}`, `DELETE client|provider/notifications/{id}`, `DELETE client|provider/delete_all_notifications`. Shapes, fields, order and messages unchanged.

No frontend change is needed. As before: opening the list marks every notification read (the list itself still shows the old `read_at` / `is_readed`), and opening one marks it read.
