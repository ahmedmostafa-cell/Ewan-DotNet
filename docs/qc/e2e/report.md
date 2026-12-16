# E2E report — Vue Admin and Vue Provider on the .NET API (2026-12-10, re-run 2026-12-16)

**Re-run 2026-12-16 (G-09):** API branch `g09-post-g08-followups` (local, seed small/42) · Vue Admin
`feature/dotnet-integration` @ `1ee77ea` · Vue Provider @ `b29a9ef`. C10 applied (AD-FN-11 `/403` without the roles
request; `test.fail` dropped on AD-FN-07, AD-FN-12, PP-FN-06). **42 / 42 pass** (2.8 min). An earlier full run failed
AD-FN-01 once (Orders table empty for 15 s on the first admin test, cold Vite compile; same symptom as E2E-04); it then
passed 3× alone and in the full run. The table below is updated for the four changed cases.


**Stack under test:** API `main` @ `6e82ab1` (local, seed small/42) · Vue Admin `feature/ui-unified-shell` @ `55cb22a` ·
Vue Provider @ `cb2093a` · Chromium 131 (Playwright 1.49.1), desktop 1440×900 and Pixel 7.

**Result: 42 / 42 as expected** (39 pass, 3 known front-end gaps fail as expected). Final full run 6.8 min, then the one
corrected case (AD-FN-12) re-run 3×. How to run: [README.md](README.md).

## Results

| ID | Check | Desktop | Mobile |
|---|---|---|---|
| setup | Sign in through the real pages: superadmin, accountant (email), provider1 (+966 phone) | ✅ | — |
| AD-SMK-01 | Admin Home loads its statistics | ✅ | ✅ |
| AD-SMK-02 | Orders: list API 200 with rows, rows rendered | ✅ | ✅ (cards) |
| AD-SMK-03 | Withdrawals: list with rows | ✅ | ✅ |
| AD-SMK-04 | Coupons: list with rows | ✅ | ✅ |
| AD-SMK-05 | Roles: list with rows | ✅ | ✅ |
| AD-SMK-06 | Cities: list with rows | ✅ | ✅ |
| AD-FN-01 | Orders "In the way" card → only `in_the_way` orders, URL keeps the filter | ✅ | |
| AD-FN-02 | Order number → details page (`orders/{id}` 200, items table) | ✅ | |
| AD-FN-03 | Withdrawals "Pending" card → only pending, Accept / Reject shown | ✅ | |
| AD-FN-04 | Coupon form: empty save → field errors, nothing sent | ✅ | |
| AD-FN-05 | Coupon: add (image, %, limits, Riyadh period) → 201; edit form pre-filled with code and amount | ✅ | |
| AD-FN-06 | Roles list includes the accountant role | ✅ | |
| AD-FN-07 | Cities: Country column / filter | ✅ (G-09: front-end fixed, `test.fail` removed) | |
| AD-FN-08 | Language → English: shell leaves RTL, English headings | ✅ | |
| AD-FN-09 | Wrong password → refused, stays on sign-in | ✅ | |
| AD-FN-10 | Accountant reads Orders and Withdrawals | ✅ | |
| AD-FN-11 | Accountant opens Roles → access-denied page `/403`, `GET dashboard/role` never sent (G-09, C10) | ✅ | |
| AD-FN-12 | Menu hides Roles from the accountant | ✅ (G-09: front-end fixed, `test.fail` removed) | |
| PP-SMK-01 | Provider Home (`provider/home`), wallet and order-status links | ✅ | ✅ |
| PP-SMK-02 | Orders list with rows | ✅ | ✅ |
| PP-SMK-03 | Products list with rows | ✅ | ✅ |
| PP-SMK-04 | Wallet: balance + one row per movement (`all_transations`) | ✅ | ✅ |
| PP-FN-01 | Orders "Pending" card → only pending | ✅ | |
| PP-FN-02 | Order → details (`provider/orders/{id}` 200) | ✅ | |
| PP-FN-03 | Withdrawal form: empty → "required", nothing sent | ✅ | |
| PP-FN-04 | Withdrawal: valid request sent (staff see it pending); a second one while pending → 422 shown | ✅ | |
| PP-FN-05 | Language → English | ✅ | |
| PP-FN-06 | "My withdrawal requests" list | ✅ (G-09: front-end fixed, `test.fail` removed) | |
| PP-FN-07 | Wrong password → refused, stays on sign-in | ✅ | |

## Findings (new in this run)

The register (`docs/open-points.md`) is closed: every story is delivered, and its fence refuses an open row whose
closing story is delivered. E2E findings therefore live here until the owner schedules them.

| ID | Severity · side · kind | Finding | Evidence | Recommendation |
|---|---|---|---|---|
| E2E-01 | Medium · BE/FE · design (extends F312) | **Normal use reaches the rate limit.** 60 requests/min per user; one admin Orders visit fires ~11 calls (7 order lists for the cards and table, clients, providers, profile, notifications), the provider Home 11. Clicking through 5–6 screens in a minute gets 403s, which the portals show as "access denied" or empty lists. | Parallel run: empty tables and uncaught `AxiosError` on Orders/Roles/Withdrawals; API answered 403 on `profile`, `login`, `role`; clean once paced. | F312 kept 60/403 for Laravel parity. Raise the dashboard/provider limit (or key it per route group) and/or answer 429 so the portals can tell throttling from a refusal; FE: fewer calls per screen (one counts call). |
| E2E-02 | Low · BE · bug (Laravel parity) | **A corrupt image upload answers 500**, not 422. The coupon rule is `nullable|file` (as in Laravel's `CouponRequest`), then `SkiaImageReencoder` throws "Image source not readable" (Laravel's `Image::make` threw too). Same path for every upload via `LaravelUploads.UploadImage`. | `POST /api/dashboard/coupon` with a PNG header + junk → 500; API log `InvalidOperationException` at `SkiaImageReencoder.cs:29`. | Validate decodability (`image` rule) or map the re-encoder failure to 422 `errors.image`. |
| E2E-03 | Low · BE · bug | **Client-aborted requests are logged as unhandled 500s.** When the browser drops a request (navigation, a filter change cancelling the old call), `OperationCanceledException` reaches `LaravelExceptionMiddleware` and is logged at `fail` with status 500. No user sees it, but it pollutes error monitoring. | 44 `OperationCanceledException` "Unhandled exception" entries in one run, on `dashboard/orders`, `coupon`, `unread-notification-count`, `providers_without_pagination`. | When `HttpContext.RequestAborted` is cancelled, end quietly (499, debug log) instead of 500. |
| E2E-04 | Low · FE · bug (not reproduced) | Admin Orders once showed the empty state ("no orders yet") under a pager reading "1–15 of 112" on the first, cold load. | 1 of 4 early runs (before pacing — may be E2E-01); not seen in 3 repeats or later full runs. | Watch for it; if it recurs, check the `lastRequest` guard in `views/company/orders/index.vue` against the status-card calls. |

**Status 2026-12-11:** E2E-01, E2E-02 and E2E-03 are fixed by story **E-01** (`specs/E01-e2e-fixes/`): signed-in users get `Laravel:AuthenticatedRateLimit` requests per minute (default 240; per-IP traffic stays 60, still 403 over the limit), an unreadable image answers 422 on its field, and requests the client aborts end with 499 and a Debug log. E2E-04 stays on watch.

**Confirmed known gaps (FE-47, not new):** F300 (no role-aware menu), F422 (cities country column/filter), FE-43
(provider's own withdrawal list). **Dev-only note:** the admin's Vite HMR client tries `ws://127.0.0.1:3032` when served on
another port (console error only).

## Client app (Android emulator, Maestro)

App: Flutter `release` @ `15ae214` debug build pointed at `10.0.2.2:8000` · emulator Pixel 6, Android 14 (API 34) ·
Maestro 2.13.0. **6 / 6 flows passed** (5 min 15 s). Flows and how to run: [`e2e/mobile/`](../../../e2e/mobile/README.md).

| ID | Check | Result |
|---|---|---|
| CA-M-01 | Visitor home: seeded categories (Women's / Men's clothing, Dresses …); vouchers list WELCOME10 and the QC coupons, **not** VIP50 (targeted, F-08) | ✅ |
| CA-M-02 | Wrong password → stays on sign-in, no account menu | ✅ |
| CA-M-03 | client1 signs in (+966 phone + password) → account menu | ✅ |
| CA-M-04 | My Orders matches `client/orders` (newest #95, #52, #84 …); order #95 opens with its items and address | ✅ |
| CA-M-05 | My Wallet: 0.00 SAR, as `client/wallet_transations`; withdraw action; empty movements | ✅ |
| CA-M-06 | Signed in, client1 sees VIP50 (targeted at them) next to WELCOME10 — F-08 end to end | ✅ |

Cross-app check: the coupons created by the browser suite (AD-FN-05) appear in the app's vouchers list minutes later.
No new findings. Environment-only: images are placeholders (see the mobile README note).

## Not covered by this run

Screens outside the requested set (products review, clients/providers, settings, notifications send, returns, ratings)
remain covered by the manual suite (AD1–AD8, PP1–PP3). Card payments (Tap) need the sandbox and are manual. Client-app flows beyond the six above (cart, checkout, returns, notifications, Tap payments, the
unbuilt FE-41/43/44/45 screens) stay in the manual suite (CA1–CA4).
