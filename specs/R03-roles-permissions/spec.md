# Feature Specification: Roles & Permissions (R-03)
**Branch**: `r03-roles-permissions` · **Created**: 2026-12-04 · **Input**: rev 4 row R-03 ("role/permission model,
permission catalog per admin route, server-side enforcement, seeded roles; uses the existing role/permission screens'
endpoints where they exist"); owner voice note (*roles and permissions are not applied in Laravel; apply them*);
R-01 design §7.4 (labels → categories → permissions, editor attributes, one role per staff user, superadmin bypass).

## Context & ground-check (measured in origin/release)
- `routes/api/dashboard.php`: every dashboard route is guarded **only** by `auth:api`. `AdminMiddleware` (the
  permission check) is applied to web routes only, so **no API permission is enforced**.
- Dashboard login (`Auth/LoginRequest`) accepts only `superadmin`/`admin` users, but it issues the same JWT guard as
  the apps — **a client's or provider's app token is accepted by every dashboard endpoint**.
- Permission key format (web `AdminMiddleware` + `User::hasPermissions`): `{resource}.{action}`, actions
  `index/store/show/update/destroy`; superadmin bypasses; implications: `index` is allowed by `update` or `destroy`;
  `show` by `index`. Keys are stored in `permissions.back_route_name` (free text in the admin editor).
- Resources (`Permission/*Resource.php`): labels and categories expose **`key`** and `icon`; permission translations
  use **`title`**. R-01 lacked `key` and named the field `name` → schema correction here.
- Vue admin: never calls `get_my_permissions` / `admin_side_bar`; its axios plugins route any **403 to `/403`** —
  refusals fit the existing UI.
- 194 dashboard routes in `docs/dotnet-migration/route-story-manifest.md`; .NET has no dashboard endpoint yet
  (Phase P ports them).
- **Scope**: hybrid (tables exist; catalog, enforcement, seed and schema correction missing).

## User scenarios
- **US1 (P1) — only staff reach the dashboard API.** A client or provider token on any dashboard endpoint is refused.
- **US2 (P1) — staff reach only what their role allows.** An accountant can read orders and handle withdrawals but
  cannot edit countries or roles; superadmin reaches everything; inactive or banned staff are refused.
- **US3 (P1) — every dashboard route has a known permission.** Each of the 194 routes maps to a permission key, a
  staff-only rule, or anonymous (login); a ported endpoint missing from the catalog is refused (fail closed).
- **US4 (P2) — the seeded system has the catalog and roles.** R-02's seeder creates the permission tree and the roles
  superadmin, admin, accountant with sensible permissions.

## Requirements
- FR-001 Catalog: one entry per dashboard route (method + URI) → `permission:{key}` | `staff` | `anonymous`. Key rule:
  resource actions use `{first URI segment}.{action}`; other actions use the controller's resource with GET → `index`,
  DELETE → `destroy`, POST/PUT/PATCH → `update`. `staff` = login session, profile, notifications, own permissions,
  side bar, statistics. `anonymous` = login.
- FR-002 Decision (pure): allowed iff the user is staff, active, not banned, and (role slug `superadmin` or the role's
  keys grant the required key with Laravel's implications).
- FR-003 Enforcement on the dashboard route group, after authentication; refusal = Ewan's existing 403 failure body
  (`HttpStatusException(403)`), which the Vue admin already routes to `/403`.
- FR-004 Schema correction: `permission_labels.key`, `permission_categories.key`, `permission_translations.title`.
- FR-005 Seeder: labels/categories/permissions from the catalog; roles admin (all but staff/role/permission
  management) and accountant (orders, returns, rates, clients, providers, wallets, withdrawals, read only except
  withdrawals); superadmin linked to all.
- FR-006 Frontend handoff FE-1: refusals now happen; recommend using `get_my_permissions` to hide menu items.

## Clarifications
### Session 2026-12-04 (loop policy: answered with recommendation)
- Q: Refusal body? → A: Ewan's existing 403 failure body (design D9 path) — no new shape for the apps.
- Q: Which actions are "staff only" (no permission)? → A: login session/profile/notifications/own permissions/side
  bar/statistics — every staff member needs them to use the dashboard at all (Laravel's `$public_routes`).
- Q: Fail open or closed for an unmapped dashboard route? → A: closed (403) plus a fence test that the catalog covers
  every manifest route.

## Success criteria
SC-001 catalog covers 194/194 routes. SC-002 decision table tests (roles × keys × implications × inactive/banned/
non-staff). SC-003 filter refuses a client token and an unpermitted staff token and lets a permitted one through on a
real endpoint pipeline. SC-004 seeded roles behave per FR-005 on MySQL. SC-005 red demos.

## Out of scope
Porting the role/permission/manager endpoints themselves (Phase P), identity switch to the new schema (R-04).
