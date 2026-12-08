# Plan: S-052

- `Features/Notifications/DashboardNotificationFeatures.cs`: `ListStaffNotifications`, `CountStaffUnread`, `PickBroadcastRecipients` (validation + audience), `TouchStaffNotification` (staff-only lookup; show/read mark read, delete).
- `Endpoints/Notifications/DashboardNotificationEndpoints.cs`; `NotificationEndpoints.Resource(…, dashboard: true)`; `ClientOrderEndpoints.StaffSender` (one declaration of the staff `sender_data`, now used by checkout, withdrawals and broadcasts).
- Golden `S-052/dashboard-notifications`; `DashboardNotificationEndpointTests` (Trait S052).
