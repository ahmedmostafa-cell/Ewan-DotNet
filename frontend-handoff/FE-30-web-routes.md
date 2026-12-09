# FE-30 — Web routes (S-054)

No app change. Laravel's `routes/web.php` belonged to the retired Blade admin:
1. `GET /test` still answers `true`.
2. `/`, `dashboard/login`, `activate/{code}`, `setPassword`, `password/*`, `logout` and `broadcasting/auth` now answer 404 `{status: fail, message, data: null}` — in Laravel they redirected into missing pages (500), failed their CSRF check (419) or answered an empty 200. The Vue admin signs in through `POST /api/dashboard/login`, which is unchanged.
