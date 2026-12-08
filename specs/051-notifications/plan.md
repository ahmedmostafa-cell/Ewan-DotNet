# Plan: S-051

- `Features/Notifications/NotificationFeatures.cs`: `ListNotifications` (page, then mark all read), `CountUnreadNotifications`, `ShowNotification` (own by UUID, mark read), `DeleteNotification`, `DeleteAllNotifications`.
- `Endpoints/Notifications/NotificationEndpoints.cs`: client and provider routes (unread count before the resource routes), `NotificationResource` (decision 2). `Program.cs` maps them.
- Golden `S-051/notifications` (seed `full+checkout+media`); `NotificationEndpointTests` (Trait S051).
