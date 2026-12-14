# Plan: G-06

| File | Change | FR |
|---|---|---|
| `Features/Categories/CategoryExtras.cs` (`ClientView`), `Features/People/PeopleViews.cs` | `IsBanned`, `BanReason` on the view (optional trailing members, filled in the one place views are built). | FR-1 |
| `Features/People/DashboardPeopleFeatures.cs` | `BanClient` (validate `ban_reason`, set flag + reason), `UnbanClient` (clear both); one private `StandingAsync` writes them together. | FR-2 |
| `Endpoints/People/DashboardPeopleEndpoints.cs` | Map the two routes (answer: client resource + `client_banned` / `client_unbanned` message); `Item(...)` adds the ban keys on the client lists only; `Client(...)` adds them to the resource. | FR-1, FR-2 |
| `Lang/ar.json`, `Lang/en.json` | `dashboard.messages.client_banned`, `client_unbanned`. | FR-2 |
| `tools/permission_catalog.py` → `dashboard-permissions.json`; `docs/architecture/approved-route-additions.md`; `SeedData.ActionTitle("ban")` | Key `client.ban`; two additions owned by G-06. | FR-3 |
| `TraceabilityMatrix` addition-owner pattern; `DashboardAuthorizationTests` additions count | Accept `G-NN` owners; 18 → 20 additions. | FR-3 |
| `docs/open-points.md`, `OpenPointsRegisterTests`, `FE-52`, `fe-reply-2026-12-14-triage.md`, `active-stories.txt` | Rows, final story G-07, handoff, triage, activation (route gate for the additions). | FR-4 |

## Tests (`Category=G06`)
1. Ban → 200 with flag/reason/message; the client's token is refused 403 with the reason; details, `clients_without_pagination` and the paged list show the keys after the old ones; ban again replaces the reason; unban (ar message) clears both; the same token works again; a second unban is 200; `is_active` unchanged.
2. Missing / too short reason → 422 `errors.ban_reason`; a provider id and an unknown id → 404; the accountant → 403 on both routes; nothing refused is saved; the provider list has no `is_ban`.

## Verification
Build `--no-incremental` → G06 → S033 + unit project → format → full contract replay. Red demos: R1 accountant given `client.ban` → test 2 red; R2 unban keeps the reason → test 1 red.
