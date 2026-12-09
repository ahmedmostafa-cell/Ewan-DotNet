# Verification Record: Q-01 — phone digit rules

**Date:** 2026-12-09 · **Branch:** `q01-phone-digits` (from `origin/main`, merged with `c9fd52e` / PR #62) · **Verifier:** Claude (decisions taken on the owner's behalf)

## Baseline (untouched code)
`dotnet test --solution Ewan.sln --no-build --filter-trait S020/S027/S028/S029`: 75/75 pass. `dotnet build Ewan.sln --no-incremental`: 0 warnings.

## Evidence
| Gate | Command | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln --no-incremental` | 0 errors, 0 warnings |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean |
| Q-01 tests | `dotnet test --project tests/Ewan.IntegrationTests --filter-trait "Category=Q01"` | 9/9 pass |
| Full suite (post-merge, includes S003/S005 replay + traceability, S020/S027/S028/S029, S055 flows) | `dotnet test --solution Ewan.sln --no-build --coverage …` | 1651/1651 pass (unit, integration 52 min, contract 59 min) |
| Coverage | `tools/coverage-gate.ps1 -ResultsDirectory TestResults` | PASS — 609 classes at 100% line and branch |
| Open-points fence | `dotnet test --project tests/Ewan.UnitTests --filter-trait "Category=OPEN"` | 16/16 pass |
| Red demos R1–R4 (`evidence/red/`) | Laravel's `10,23` restored at one call site each | R1 3 fail · R2 3 fail · R3 1 fail · R4 2 fail; sources restored, touched, rebuilt |
| Goldens | three scenarios re-recorded from Laravel (`tools/Ewan.GoldenRecorder --scenario …`) | first replay: 5 scenarios differed only at the 7 predicted steps (23 differences, measured, now `deltas/Q-01.json`); full replay green |

## Failing-set name-diff
Baseline (S020/S027/S028/S029): none failing. After: none failing. Two S-029 tests changed on purpose (they saved 10-digit Saudi numbers the fix now refuses): `Store_update_…form` sends a 9-digit phone; `Add_phone_refuses_a_phone_another_provider_holds` holds a 9-digit phone.

## Corrections to predictions
- The QC note "contact form also used by provider/other sides" holds: one rule set serves `client/contact` and `provider/contact`; and `add_phone`/`verify_phone` share one handler for both apps, so F104's fix also covers the provider routes (Laravel had the same 10–23 rule in `Provider/User/AddPhoneRequest`, `VerifyCodeRequest`).
- No other live `10,23` rule exists (commented-out lines in `Dashboard/Provider/ProviderRequest.php` and `Client/User/EditProfileRequest.php` only).

## Decisions taken for the owner (please review)
`spec.md` Clarifications 1–4: country digit rule as sign-up uses it (check_code, store phone: `digits:<phone_number_limit>` with an 8–23 fallback; add/verify_phone: `phone_number_by_country`); contact keeps an 8–23 bound; goldens re-recorded with Egyptian numbers + deltas; Q-01 not in `active-stories.txt` (rows owned by the route stories; delivery marked in `docs/open-points.md`).

## SC coverage
SC-1 → `Provider_password_reset_finishes_for_a_nine_digit_saudi_phone` · SC-2 → `Phone_change_accepts_a_nine_digit_saudi_phone` (client, provider), `Contact_accepts_a_nine_digit_saudi_phone_and_keeps_the_8_to_23_bound` · SC-3 → `Store_phone_takes_the_digit_count_of_the_phone_code_in_effect`.

## Traceability
Five `branch:Q-01:*` rows (owners S-020, S-027, S-028 ×1, S-029 ×2), each with a golden and tests that resolve (S005 green).

## Frontend impact
`frontend-handoff/FE-33-phone-digits.md` — Vue Provider store form still checks 10–23 (open `fe-handoff` row FE-33, Z-01); Flutter none.
