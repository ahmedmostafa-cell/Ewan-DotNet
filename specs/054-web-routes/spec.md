# Feature Specification: S-054 — web routes

**Story:** S-054 · **Branch:** `p38-web-routes` (stacked on S-053) · **Scope:** extend-only (no migration)

## Ground check (exists vs missing)
- Exists: `LaravelErrors.ForStatus` (Laravel's JSON "page not found"); the route-table gate (every route of a delivered story must be served).
- Missing: Laravel's 12 `routes/web.php` routes.

Laravel (origin/release): `routes/web.php`; `Auth/LoginController` (+ `AuthenticatesUsers`), `ForgotPasswordController`, `ResetPasswordController`; `BroadcastServiceProvider` + `routes/channels.php`; `config/broadcasting.php` (`default` = `null`). Design row S-054: "per-route port/404 decision, `broadcasting/auth` dropped, `GET /test` kept".

Probe (recorded from Laravel, all 12 routes plus the locale-prefixed forms):
| Route | Laravel |
|---|---|
| `GET /test` | 200 `true`, `text/html; charset=UTF-8` |
| unprefixed GETs (`/`, `dashboard/login`, `activate/x`, `password/reset[/x]`) | 302 to `/{ar\|en}/…` (locale from the session) |
| `/{ar\|en}/…` GETs | 500 — the Blade views are missing (`site.index`, `getPassword`, the password views); only the old login form renders |
| every POST (`dashboard/login`, `setPassword`, `password/email`, `password/reset`, `logout`) | 419 CSRF token mismatch |
| `GET\|POST broadcasting/auth` | 200, empty (the `null` broadcaster; the channels are another project's `ma7ta_*`) |

## Clarifications (self-answered, loop policy — owner may revisit)
- **Decision 1 (kept):** `GET /test` answers `true` as `text/html; charset=UTF-8`, as Laravel.
- **Decision 2 (retired):** the other 11 routes belonged to the retired Blade admin. Even a successful Blade login lands on `dashboard/`, whose web routes are all commented out. No app calls them (the Vue admin uses `/api/dashboard/*`). They answer Laravel's own "page not found" (404 `{status: fail, message: "الصفحة غير موجودة", data: null}`, what Laravel answers for any unknown path), which also removes a session-cookie login surface.
- **Decision 3 (dropped, design):** `broadcasting/auth` is retired with them (no broadcaster is configured; nothing subscribes).

## Requirements
- FR-1 the 12 routes are served (route-table gate) with decisions 1–3.
- FR-2 golden from Laravel for `/test`; integration tests for every route.
