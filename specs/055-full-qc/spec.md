# Feature Specification: S-055 — full QC

**Story:** S-055 · **Branch:** `p39-full-qc` (stacked on S-054) · **Scope:** QC of the whole port (hybrid: tests + docs + fixes for what QC finds; no migration)

Design row S-055: "Full QC: `qc-test-plan` + `qc-playwright-runner` (forked/parameterised) + Flutter API flow suites". Rev 4
(2026-12-04) retired coexistence: there is no gateway and Laravel is not run beside .NET, so QC targets the .NET API
alone, with Laravel's goldens as the contract reference.

## Ground check (exists vs missing)
| Item | State |
|---|---|
| Per-story behaviour tests (S-016…S-054), goldens, route-table gate | exist — each story tests its own routes |
| Tests that cross stories the way the apps do (sign-up → shop → store → dashboard) | **missing** |
| Manual QC suite (`qc-test-plan`) | **missing** (`docs/qc/` absent) |
| `qc-playwright-runner` | **not available** in this environment (Senux has `qc-run-loop`, a multi-agent headed-browser loop tied to its repo) |
| Consumer call inventories | exist: analysis 07 (Vue Admin), 08 (Vue Provider), 09 (Flutter) |

## What QC found (measured by the flow suites, each confirmed in the source)
| # | Finding | Evidence | Decision |
|---|---|---|---|
| Q1 | **Sign-up never completes from the app.** The Flutter `release` OTP screen posts `client/verify` with `country_id`, `phone`, `code` and no `phone_code` (`check_code/bloc/events.dart:27`). Laravel's `VerifyRequest::rules()` looks the account up by the raw `phone_code` (its `country_id` → `phone_code` line is commented out), so the lookup is `phone_code IS NULL` → 404; S-026 reproduced it (golden step `register-verify-login` #12 records Laravel's 404 for exactly that body). | flow `A_new_client_…` failed at verify | **Fix (rev 4 "fix bugs")**: an absent `phone_code` comes from `country_id`, as in every other client auth request. Same URL, same request, same success shape; a 404 becomes the success the app expects. Delta registered on the S-026 golden. |
| Q2 | **Product details never load on `release` builds.** The app calls `GET /api/v2/client/products/{id}` (`server_gate.dart:508-520` rewrites the URL). It is an approved addition owned by S-039 (`approved-route-additions.md`, analysis 10 FN-1/R-46), but S-039 shipped without it: the route-table gate only demanded Laravel's routes. | flow failed with 404 on the product page | **Serve** the alias (same handler as v1). **Fence**: the gate now also demands every approved addition whose owner story is delivered. |
| Q3 | **A push problem fails a committed request.** With no Firebase credentials (or an OAuth answer without `access_token`) `FcmPushNotifier` throws, as PHP did; a client's order cancel then answers 500 although the cancel committed. | flow failed at `cancel_order` (500) | **Fix**: the push is logged and counted as not sent; the request answers as it would with a delivered push. Same for every push call site (one declaration). |

## Clarifications (self-answered, loop policy — owner may revisit)
- **Decision 1 (QC target):** the .NET API alone (rev 4: no coexistence). Laravel's goldens stay the contract reference.
- **Decision 2 (flow suites):** API scenario suites in `tests/Ewan.IntegrationTests/Flows` (Trait S055) drive the apps' journeys on the R-02 simulation seed exactly as the consumers send them: the Flutter client (sign-up → product → favourite → cart → address → cash checkout → orders → cancel → wallet → withdrawal → rating), the Vue provider portal (orders, status changes to finished, reviews) and the Vue admin portal (order, ratings, statistics, withdrawals) with the R-03 role boundaries (accountant decides withdrawals, is refused wallet adjustments and order deletion; app tokens never reach the dashboard). They run in CI with every other test.
- **Decision 3 (manual suite):** `qc-test-plan` writes `docs/qc/` — smoke, functional per area, coverage matrix — UI-driven, from the live screens of the three consumers.
- **Decision 4 (browser E2E deferred, flagged):** `qc-playwright-runner` does not exist here; forking Senux's multi-agent loop and running the Vue portals against a local API is a separate piece of work whose value depends on the deployed environment (R-05). The flow suites cover the same API sequences the portals send. Owner may ask for the browser run after R-05.

## Requirements
- FR-1 flow suites for the client, provider and admin journeys pass on the simulation seed (CI).
- FR-2 Q1–Q3 fixed with red-first demos; S-026 golden delta for Q1; gate fact for Q2.
- FR-3 `docs/qc/` manual suite with a coverage matrix and its gap list.
- FR-4 frontend handoff FE-31 (no app change; the three fixes make existing app calls work).
