# Ewan .NET backend: project status report

**Date:** 2026-12-11 · **Repository:** `ahmedmostafa-cell/Ewan-DotNet` (branch `main`) · **Audience:** front-end developers taking over the Vue Admin, Vue Provider and Flutter apps.

## 1. At a glance

| Area | Status | Notes |
|---|---|---|
| Backend development (Laravel → .NET rewrite) | ✅ Finished | 80 pull requests merged (#1–#80), last one 2026-12-10 |
| New client features (couriers, accountant, Tabby/Tamara, targeted coupons) | ✅ Finished on the backend | Front-end screens still to be built (section 5) |
| Automated backend tests | ✅ Passing in CI | Unit, integration, contract replay, plus a 100 % coverage gate |
| Manual QC test suite | ✅ Written | 1,452 functional cases and 45 smoke cases |
| End-to-end tests through the real front ends | ✅ Run | Playwright (web) 42/42 as expected · Maestro (mobile) 6/6 |
| Backend follow-ups from E2E | ✅ Fixed | E2E-01, E2E-02, E2E-03 fixed by story E-01 (section 4) |
| Front-end work | 🔴 Pending | One list: [`frontend-handoff/FE-47-consolidated.md`](../../frontend-handoff/FE-47-consolidated.md) |
| Owner actions (keys, hosting) | 🔴 Pending | Section 4.2 |

**Ground rule for the front ends.** The .NET API keeps Laravel's URLs, request fields, response shapes, error formats and tokens. Existing screens keep working without changes. Front-end work is only needed for the bug fixes, new features and permission changes listed in section 5.

## 2. Development finished

### 2.1 Foundation and compatibility layer

| Story | What was built | PR |
|---|---|---|
| S-001 | Solution scaffold, CI and coverage gate | #1 |
| S-002 | Database session contract (Laravel-compatible MySQL) | #2 |
| S-003 / S-004 / S-005 | Golden-contract harness (records Laravel's answers and replays them against .NET), seed snapshot, traceability matrix | #3–#5 |
| S-006 / S-007 / S-008 | Laravel-identical requests, responses, errors, CORS and Arabic/English localisation | #6–#8 |
| S-009 | JWT login tokens (existing tokens still accepted), bcrypt passwords, logout revocation | #9 |
| S-010 | Rate limiter (`X-RateLimit-*` headers) and trusted proxies | #10 |
| S-011 | File uploads and image pipeline | #11 |
| S-012 / S-014 | Push (Firebase), SMS (OurSMS), notifications, shared write rules | #12, #13 |

### 2.2 New database, roles and deployment

| Story | What was built | PR |
|---|---|---|
| R-01 | New database schema: 81 tables, EF Core code-first migrations | #14–#17 |
| R-02 | Simulation seeder: one command fills realistic demo data | #18 |
| R-03 | Roles and permissions **enforced on the server** for the dashboard API | #19 |
| R-04 | Harness clean-up | #20 |
| R-05 | Deployment: migrate on start, readiness check, Docker Compose and runbook | #61 |

### 2.3 API ported from Laravel (same URLs and shapes)

| Area | Stories | PRs |
|---|---|---|
| Countries, cities, districts | S-016, S-017, S-018 | #21–#23 |
| Content pages, settings, help pages, sliders | S-019, S-020, S-021 | #24, #25, #59 |
| Categories, colours/sizes, features, rate titles, reject reasons | S-022 – S-025 | #26–#29 |
| Client auth and account, addresses | S-026, S-027 | #30, #31 |
| Provider auth and account | S-028, S-029 | #32, #33 |
| Staff auth, managers, roles, permissions | S-030 – S-032 | #34–#36 |
| Dashboard client and provider lists | S-033 | #37 |
| Products: provider, own products, dashboard, V2, verification, client catalogue | S-034 – S-039 | #38–#43 |
| Favourites, cart, coupons | S-040 – S-042 | #44–#46 |
| Checkout, client orders, provider orders, dashboard orders | S-043 – S-046 | #47–#50 |
| Returns, ratings | S-047, S-048 | #51, #52 |
| Wallets, withdrawals | S-049, S-050 | #53, #54 |
| Notifications (client, provider, dashboard) | S-051, S-052 | #55, #56 |
| Statistics, provider home | S-053 | #57 |
| Web routes (retired Blade admin answers 404) | S-054 | #58 |
| Full QC pass with three fixes | S-055 | #60 |

### 2.4 Bug fixes after QC

| Story | Fixes | PR |
|---|---|---|
| Q-01 | Phone digit rules (9-digit Saudi numbers accepted) | #63 |
| Q-02 | Provider access and data scoping | #64 |
| Q-03 | Small backend fixes (page links, minimum wallet, category guard, FCM update, localisation) | #65 |
| Q-04 | Money correctness: Tap payment verification, top-up limits, free shipping, return credit | #66 |
| Q-05 | Staff, authentication and dashboard fixes | #67 |
| Q-06 | App-facing fixes (lists, pushes, store pages, returns, statistics) | #68 |

### 2.5 New client features (backend done; screens pending, section 5)

| Story | Feature | API ready | PR | Front-end note |
|---|---|---|---|---|
| F-01 | Delivery men: admin CRUD | ✅ | #69 | FE-39 |
| F-02 | Assign orders to a delivery man, filter by courier, print sheet with QR | ✅ | #70 | FE-40 |
| F-03 | Client confirms receipt by code/QR, staff override, order timeline | ✅ | #71 | FE-41 |
| F-04 | Accountant role: vendor statements and payouts | ✅ | #72 | FE-42 |
| F-05 | Cash collections and withdrawal flows | ✅ | #73 | FE-43 |
| F-06 | Tabby payments (behind configuration) | ✅ | #74 | FE-44 |
| F-07 | Tamara payments (behind configuration) | ✅ | #75 | FE-45 |
| F-08 | Targeted coupons (specific users or segments) | ✅ | #76 | FE-46 |
| Z-01 | Closing story: every open point closed; consolidated front-end list FE-47 | ✅ | #77 | FE-47 |

## 3. Testing finished

### 3.1 Automated (run on every pull request in CI)

| Suite | What it proves | Result |
|---|---|---|
| Unit tests (`tests/Ewan.UnitTests`) | Business rules, compatibility layer, open-points register fence | 1,620 / 1,620 passed |
| Integration tests (`tests/Ewan.IntegrationTests`) | Every endpoint against a real MySQL and Redis (314 test methods) | Passing in CI |
| Contract replay (`tests/Ewan.ContractTests`) | .NET answers match the recorded Laravel answers (status, headers, body, side effects), apart from registered, documented deltas (`tests/Ewan.ContractTests/deltas/`, each citing its story) | 116 / 116 scenarios |
| Coverage gate | 100 % line and branch coverage on Domain, Application and API compatibility code | Green (last run: PR #80) |
| Format / build | `dotnet format --verify-no-changes`, `dotnet build` | Clean |

### 3.2 Manual QC suite (`docs/qc/`)

| Item | Count | Where |
|---|---|---|
| Smoke cases | 45 | [`docs/qc/smoke.md`](../qc/smoke.md) |
| Functional cases | 1,452 (1,218 built · 142 partial · 92 gap) | [`docs/qc/functional/`](../qc/functional/) |
| Coverage matrix (story / endpoint / FE note → cases) | — | [`docs/qc/coverage-matrix.md`](../qc/coverage-matrix.md) |

"Partial" and "gap" mean the backend is ready but the front-end screen is missing or defective (section 5).

### 3.3 End to end through the real front ends

| Suite | Apps | Result | Report |
|---|---|---|---|
| Playwright (`e2e/`) | Vue Admin `feature/ui-unified-shell` @ `55cb22a`, Vue Provider @ `cb2093a`; desktop and mobile | **42 / 42 as expected**: 39 pass, 3 fail as expected because of known front-end gaps (F422 city country column, F300 role menu, FE-43 provider withdrawal list) | [`docs/qc/e2e/report.md`](../qc/e2e/report.md) |
| Maestro (`e2e/mobile/`) | Flutter client `release` @ `15ae214`, Android 14 emulator | **6 / 6 passed** (home, wrong password, sign-in, orders, wallet, targeted coupon) | [`e2e/mobile/README.md`](../../e2e/mobile/README.md) |

## 4. Pending

### 4.1 Backend (us)

| ID | Problem | Severity | Status |
|---|---|---|---|
| E2E-01 | The 60 requests/minute limit is reached by normal dashboard use; screens then show "access denied" or empty lists | Medium | ✅ Fixed (E-01): signed-in users get `Laravel__AuthenticatedRateLimit` per minute (default 240); anonymous traffic stays 60/min; still 403 over the limit |
| E2E-02 | Uploading a damaged image returns 500 instead of a validation error | Low | ✅ Fixed (E-01): 422 on the upload's field with the "must be an image" message |
| E2E-03 | Requests cancelled by the browser are logged as server errors (log noise only) | Low | ✅ Fixed (E-01): ends with 499, logged at debug level |
| E2E-04 | Admin Orders showed an empty table once on a cold load; not reproduced | Low · front end | Watch; probably caused by E2E-01 |

### 4.2 Owner actions (access and keys; code is ready behind configuration)

| Item | Why it matters | Runbook |
|---|---|---|
| Railway access for the dev-server deploy | Nothing is hosted yet; everything runs locally / Docker Compose | `docs/deploy/README.md` "Dev server on Railway" |
| Firebase service-account credentials | Push notifications | "Waiting on the owner" |
| OurSMS token | Verification codes reach users only by SMS in Production | "Codes and SMS" |
| **Rotate both Tap keys** and set `Tap__SecretKey` on the server | The Flutter app embeds Tap secret keys (security, Q04-N1) | "Tap payment verification" |
| Tabby keys / Tamara keys | Go-live of the new payment methods (after FE-44 / FE-45 ship) | "Tabby", "Tamara" |
| Create `AppGenesis-EG/Ewan-DotNet` | Organisation copy of the repository | `docs/STORY-LOOP.md` §7 |

## 5. Pending for the front-end developer

The full, line-by-line list (file, line, what to change) is **[`frontend-handoff/FE-47-consolidated.md`](../../frontend-handoff/FE-47-consolidated.md)**. It was checked against the current front-end code on 2026-12-10. Earlier notes FE-1 … FE-46 in [`frontend-handoff/`](../../frontend-handoff/) give the API details per feature.

### 5.1 Counts per app (rows in FE-47)

| App | Repository · branch | Not fixed | Partly fixed | Fixed |
|---|---|---|---|---|
| Admin portal | `Ewan-Vue-Admin` · `feature/ui-unified-shell` | 37 | 5 | 2 |
| Provider portal | `Ewan-Vue-Provider` · `feature/ui-unified-shell` | 21 | 0 | 2 |
| Client app | `Ewan-Flutter` · `release` | 27 | 2 | 0 |

Some rows are the same fix listed under two IDs (for example F400 = F300, FE-26 = F504).

### 5.2 Priorities

| # | Work | Apps | FE-47 rows |
|---|---|---|---|
| 1 | **Security first:** remove the Tap secret keys from the app (the owner rotates them) | Flutter | Q04-N1, FE-36 |
| 2 | **Permissions:** load `admin_side_bar` + `get_my_permissions` after login, switch to the API permission keys, fix the swapped 402/403 error pages. Otherwise the accountant sees the superadmin menu. | Admin | F300, F301, F302, F313, F400, F401, F501, FE-1, FE-32 |
| 3 | **New feature screens** | Admin: delivery men, assign/filter/print, mark delivered + timeline, vendor statements, cash collections, coupon audience, rate titles. Provider: returns, ratings, own withdrawals. App: receipt confirmation, own withdrawals, Tabby/Tamara, coupon notices | FE-39 … FE-46, F411, F223, F224, F130 |
| 4 | **Product forms:** keep image ids and delete via `DELETE …/images/{id}`; restore price/stock fields | Admin, Provider | F507–F510, F215, F216 |
| 5 | Remaining bug fixes (validation texts, filters, labels, pagers, push routing) | All | Rest of FE-47 |

### 5.3 How to run the backend locally

| Step | Command / place |
|---|---|
| Start API, MySQL and Redis | `cp .env.example .env` (fill MySQL and `JWT_SECRET`), then `docker compose up -d --build` |
| Seed demo data | `docker compose exec api dotnet /seeder/Ewan.Seeder.dll seed`; it prints the demo accounts (superadmin, admin, accountant, provider, client) |
| Health check | `GET <api-host>/health` → `ok` |
| Point the front ends at it | Vue `.env` API base URL; Flutter base URL (Android emulator: `10.0.2.2`) |
| Full runbook and settings table | [`docs/deploy/README.md`](../deploy/README.md) |
| Test accounts and data for manual QC | [`docs/qc/README.md`](../qc/README.md) |
