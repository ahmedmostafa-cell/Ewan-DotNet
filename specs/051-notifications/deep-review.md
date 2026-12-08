# Deep review: S-051 client and provider notifications (self-review, loop policy)

Scope read: `NotificationFeatures.cs`, `NotificationEndpoints.cs`, `Program.cs`, `NotificationEndpointTests.cs`, golden scenario `S-051/notifications`, `matrix.json` rows. Laravel: client/provider `NotificationController`, `NotificationResource`, `HasDatabaseNotifications`.

| # | Severity | Finding | Resolution |
|---|---|---|---|
| 1 | MEDIUM | First draft fell back to an empty map when the data column is not a JSON object; Laravel fails there (`+` on a non-array), and the branch was unreachable for the rows our writers produce. | Fixed: cast, so a malformed row fails as in Laravel; no dead branch. |
| 2 | LOW | The list's mass read mark (`read_at = now` on every row of the user, read ones included) rewrites old read times — Laravel's behaviour, observable in `read_at`. | Reproduced (decision 1); noted for the owner. |
| 3 | INFO | Laravel's `latest()` orders by `created_at` only; ties are broken here by id (newest first) for a stable page. | Accepted; goldens do not pin tie order. |

Red demos R1–R6 (`evidence/red/`): each mutation fails its target test; sources restored and rebuilt.
