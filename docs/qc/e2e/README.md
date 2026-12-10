# Browser end-to-end suite — Vue Admin and Vue Provider on the .NET API

Automated companion to the manual suite in [`docs/qc/`](../README.md): Playwright drives the **real** portals
(branch `feature/ui-unified-shell`) against a local .NET API and checks that each main screen fetches real data and that
the key actions work. Results and findings of the last run: [report.md](report.md).

## What runs

| Project | Viewport | Specs |
|---|---|---|
| `setup` | desktop | signs in through the real sign-in pages as `superadmin`, `accountant` (admin) and `provider1` (provider), keeps the sessions in `e2e/.auth/` (git-ignored) |
| `admin` | 1440×900 | `tests/admin/smoke.spec.ts` (6 screens) + `tests/admin/functional.spec.ts` (12 cases incl. accountant RBAC) |
| `provider` | 1440×900 | `tests/provider/smoke.spec.ts` (4 screens) + `tests/provider/functional.spec.ts` (7 cases) |
| `admin-mobile`, `provider-mobile` | Pixel 7 | the smoke specs again (lists render as cards on small screens) |

Every test also fails on an uncaught page error or an API 5xx answer (`tests/fixtures.ts`). Known front-end gaps from
`frontend-handoff/FE-47-consolidated.md` are written as the intended behaviour and marked `test.fail(...)` with the FE
item: they count as passing while the gap exists and turn red the day the front end ships the fix (then drop the mark).

## Run it

1. **API** on port 8000 with a seeded database (manual suite README, Setup §1–2): `reset --yes --scale small --seed 42`.
   Any MySQL 8 works; a throw-away container is fine (`docker run -d -p 3307:3306 -e MYSQL_ROOT_PASSWORD=… mysql:8.0`).
   Redis is needed for the rate limiter (`docker run -d -p 6379:6379 redis:7-alpine`).
2. **Portals:** in each front-end clone, point `.env` at the API (`VITE_BASE_URL=http://127.0.0.1:8000/api/dashboard`
   or `/api/provider`, `VITE_BASE_URL_V2`, `VITE_GENERAL_URL` — local change, never committed), then
   `npx vite --port 5173 --host 127.0.0.1` (admin) and `--port 5174` (provider). Use `127.0.0.1`, not `localhost`.
3. **Suite:**
   ```bash
   cd e2e
   npm ci
   PLAYWRIGHT_BROWSERS_PATH=<a disk with space> npx playwright install chromium
   EWAN_QC_PASSWORD=<SimulationSeeder.DemoPassword> npx playwright test
   npx playwright show-report        # HTML report with traces/screenshots of failures
   ```
   Override hosts with `EWAN_API_URL`, `EWAN_ADMIN_URL`, `EWAN_PROVIDER_URL`.

## Things to know

- **Rate limit:** the API allows 60 requests a minute per user (Laravel parity, F312) and a portal screen fires about
  ten calls. The suite runs one worker and waits before each test until the signed-in user has head-room
  (`waitForRateLimit`); a run takes about 7 minutes. Without that, throttled screens look broken (403 → empty lists).
- **Data:** the suite creates coupons and withdrawal requests; it rejects provider1's pending requests first so it can
  be re-run on the same database. Coupon codes are unique per run.
- **Times:** the coupon form reads dates as Riyadh time (UTC+3); `riyadhDateTime()` builds them, whatever the machine's
  zone.
