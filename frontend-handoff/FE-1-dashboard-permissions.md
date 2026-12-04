# FE-1 — Dashboard permissions are now enforced (R-03)

**Audience:** Vue Admin dashboard. **Mobile app and provider dashboard:** no change.
**Approved by:** owner, rev 4 (2026-12-04) — "roles and permissions must be applied"; permission refusals are an
allowed visible change (rev 4 handoff rules). This handoff authorizes nothing else.

## What changes
| Before (Laravel) | After (.NET) |
|---|---|
| Any valid token reached every `/api/dashboard/*` endpoint — including a client's or provider's app token. | Only active, unbanned **staff** reach the dashboard API. |
| Roles and permissions were stored but never checked by the API. | Each endpoint needs a permission key `{resource}.{action}` from the staff member's role. Superadmin needs none. |

- A refused request returns **HTTP 403** with Ewan's usual failure body. Your axios plugins already send any 403 to
  the `/403` page, so **no code change is required** for the dashboard to keep working.
- Not logged in stays **401** (unchanged).
- Always allowed for any staff member: login/logout, profile and password, own notifications, `get_my_permissions`,
  `get_my_control_permissions`, `admin_side_bar`, `statistics`.
- Laravel's implications apply: a role with `{resource}.update` or `{resource}.destroy` may also list the resource;
  `{resource}.index` may also open one item.

## Recommended (optional) improvement
Today the menu shows every page to every staff member, so a user may click into a page and land on `/403`. To hide
what the role cannot use, call the existing endpoints after login:
- `GET /api/dashboard/admin_side_bar` — the side bar tree for this user's role;
- `GET /api/dashboard/get_my_permissions` / `get_my_control_permissions` — keys (`back_route_name`) for hiding
  buttons (add/edit/delete).

## Permission keys
The full route → key list is `src/Ewan.Application/Authorization/dashboard-permissions.json` (199 entries, 129 keys).
Seeded roles: **superadmin** (everything), **admin** (everything except roles, permissions and managers),
**accountant** (orders, returns, ratings, clients, providers, wallets — read only — and withdrawal decisions).
