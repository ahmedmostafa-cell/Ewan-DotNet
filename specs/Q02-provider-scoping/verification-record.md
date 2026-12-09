# Verification Record: Q-02 — provider access and scoping

**Date:** 2026-12-09 · **Branch:** `q02-provider-scoping` (from `origin/main` fc54abc) · **Verifier:** Claude (decisions taken on the owner's behalf)

## Baseline
Full integration suite on the fixed code before the test updates: 333 pass, 4 fail — exactly the four tests that asserted
the Laravel behaviour this story changes (S-028 step 2 re-run, S-034 unscoped listing show, S-035 unscoped own-product
show, S-052 another staff member's notification). They were updated to the new rule; no other test depended on it.

## Evidence
| Gate | Command | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln --no-incremental` | 0 errors, 0 warnings |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean |
| Q-02 tests | `dotnet test --project tests/Ewan.IntegrationTests --filter-trait "Category=Q02"` (+ unit Q02) | 6/6 integration, 2/2 unit |
| Affected stories | integration `Q02 S026 S028 S029 S034 S035 S039 S052` | 60/60 pass |
| Unit suite incl. OPEN fence | `dotnet test --project tests/Ewan.UnitTests` | 1201/1201 pass |
| Full suite (S003 replay, S005 traceability, all integration) | `dotnet test --solution Ewan.sln --no-build --coverage …` | 1657/1659 (unit 1201, integration all pass in 52 min); the 2 failures were S-035 `own-products[-v2]` step 9 `body:status`/`body:message`, reported one at a time after the `status` delta — registered (`deltas/Q-02.json`, 15 entries) and S-003/S-005 re-run: full-suite replay green except S-035, whose 6 further differences (step 10 likewise) were registered; targeted S-035 replay green, S-005 traceability 17/17 |
| Coverage | `tools/coverage-gate.ps1 -ResultsDirectory TestResults` | PASS — 612 classes at 100% line and branch |
| Red demos R1–R6 (`evidence/red/`) | Laravel's behaviour restored at one site each | R1 1 fail · R2 1 · R3 1 · R4 2 + 1 unit · R5 1 · R6 1; sources restored, rebuilt |
| Goldens | 24 scenarios re-recorded from Laravel (`tools/Ewan.GoldenRecorder --story <scratch copy>`) | first replay: 89/94 pass; the 5 failing scenarios differed only at 15 measured points (the comparer reports one difference per run, so S-035 took three passes), now `deltas/Q-02.json`; rest identical to the old recordings except dates, random order codes and same-second ordering (data, shape-compared) |
| Secret scan | added lines grepped for keys, tokens, private keys, JWTs | none |

## Corrections to predictions
- Laravel's dashboard provider update nulls the account's `phone_code`/`country_id` when `country_id` is absent; the first
  recording failed at S-028's later login. The approval step now sends `country_id`.
- S-034's `{{pid}}` steps needed no delta (shape comparison); S-035's catalogue-product show did (status).

## Decisions taken for the owner (please review)
`spec.md` Clarifications 1–8: non-provider login refused with the staff answer's shape (new message `not_provider_account`),
step 2 403; `products/{id}` = product id, own listing; `own_products/{id}` own only; one standing rule on every `auth:api`
route but logout (optional-auth routes unchecked); own staff notifications only; new stores inactive until an admin
switches `is_active` on (no migration); approval step + product-id reads in the goldens; rows owned by the route stories.

## SC coverage
SC-1 → `A_client_account_is_refused_by_the_provider_portal_and_cannot_open_a_store` · SC-2 →
`Provider_product_details_take_the_product_id_and_show_only_the_stores_own_listing`,
`The_own_product_edit_form_loads_only_the_stores_own_products` · SC-3 →
`A_provider_or_client_banned_or_deactivated_while_signed_in_is_refused_on_the_next_request` · SC-4 →
`A_staff_member_shows_reads_and_deletes_only_their_own_notifications` · SC-5 →
`A_self_registered_store_stays_hidden_and_signed_out_until_an_admin_activates_it`.

## Traceability
Eight `branch:Q-02:*` rows (owners S-009, S-028 ×3, S-034, S-035, S-039, S-052), each with tests (and goldens) that resolve.

## Frontend impact
`frontend-handoff/FE-34-provider-access.md` — Vue Provider "under review" + logout on a standing 403 (open row FE-34, Z-01);
Vue Admin approves with the existing form; Flutter shows the 403 message.

## New register rows
Q02-N1 (provider routes accept any token beyond login/step 2 → Q-05), Q02-N2 (deactivated/banned stores' products stay
orderable → Q-05), DEC-Q02 (decisions, closed), FE-34 (→ Z-01).
