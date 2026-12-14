# Feature Specification: G-06 — dashboard client ban and unban

**Story:** G-06 · **Branch:** `g06-client-ban` (from `main` @ 554bdc2) · **Scope:** extend-only, no migration ·
**Input:** front-end ticket B9 (`docs/handoff/fe-reply-2026-12-14-triage.md`); rev 4 §2; owner delegation 2026-12-09.

## Ground check (exists vs missing)
| Item | .NET before | Gap |
|---|---|---|
| `users.is_ban`, `users.ban_reason` (`User.IsBanned`, `BanReason`) | Columns exist; seeded (last client banned). | none |
| Ban enforcement | `AccountStanding.Of` refuses a banned app account at login and on every authenticated app request (`LaravelAuth.cs:131`, Q-02 / QC F203): 403 `account_banned_by_admin` with the reason. | none |
| `GET dashboard/client`, `clients_without_pagination` (`SimpleClientResource` via `CategoryEndpoints.SimpleUser`) | `is_active` only. The resource is shared with orders, products, sliders, withdrawals and the provider list. | B9: no ban state |
| `GET dashboard/client/{client}` (`ClientResource`) | `is_active` only. | B9 |
| Ban / unban route | None (grep `ban` over `src/Ewan.API/Endpoints`: only the staff resource prints `is_ban`). Laravel `origin/release` has no client ban route either (`git grep -i ban origin/release -- routes app/Http/Controllers/Api/Dashboard`). | B9 |
| Permission | `client.index/show/store/update/destroy`; no ban key. | B9 |
| Consumer | Vue Admin has an unused `Switcher.vue` that would PUT `is_ban` + `ban_reason`; no screen uses it (F516 is the front-end item waiting on this). | — |

Classification: **extend-only** (two approved route additions, one permission key, additive response keys).

## Clarifications (self-answered under the owner's delegation)
- **Decision 1 (routes):** `POST /api/dashboard/client/{client}/ban` (body `ban_reason`) and `POST /api/dashboard/client/{client}/unban`, rather than accepting `is_ban` in `PUT client/{client}`. Reason: a ban needs its reason and its own permission; the update route is the profile form and stays as Laravel had it.
- **Decision 2 (key):** one new key `client.ban` for both routes (label "Ban or unban Clients" / «حظر وفك حظر العملاء»). Super admin holds every key; the accountant does not get it (read-only on clients).
- **Decision 3 (fields):** `is_ban` (bool) and `ban_reason` (string or null) are appended, after the existing keys, to the client list items (`client`, `clients_without_pagination`) and to the client resource (details, store/update answers, ban/unban answers). The shared `SimpleClientResource` elsewhere (orders, products, withdrawals, provider list) is unchanged.
- **Decision 4 (rules):** `ban_reason` `required|string|between:3,250` (Laravel 422 shape); the client is looked up first (404 for an unknown id or a non-client account, as route-model binding). Banning a banned client replaces the reason; unban clears the reason and answers 200 even when the client is not banned. `is_active` is never touched.
- **Decision 5 (effect):** no token is revoked: the standing check already refuses the banned client's next request with the reason, and lifting the ban lets the same token work again.
- **Decision 6 (register):** the second front-end reply extends the G phase: the register's final story moves from G-05 to G-07 (C17 is G-07).
- **Decision 7 (scope):** no `status=banned` list filter (not asked; the list shows the flag). Can be added on request.

## Requirements
FR-1 fields (decision 3) · FR-2 ban/unban routes (decisions 1, 4, 5) · FR-3 key, catalog, approved additions, seed label (decision 2) · FR-4 FE-52, open-points B9 closed, C17 planned in G-07 · FR-5 tests `Category=G06`, red demos for the permission and the unban (security logic).

## Success criteria
SC-1 build 0 warnings, format clean · SC-2 G06 facts green · SC-3 S033 + unit project green · SC-4 changed Application lines covered · SC-5 full contract replay green (deltas for the added keys) · SC-6 open-points, FE-52, triage.
