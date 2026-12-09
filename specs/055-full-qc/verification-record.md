# Verification Record: S-055 — full QC

**Date:** 2026-12-09 · **Branch:** `p39-full-qc` · **Verifier:** Claude (decisions taken on the owner's behalf, loop policy)

## Evidence
| Gate | Result |
|---|---|
| Flow suites `AppJourneyTests` (Trait S055) | 2/2 pass (client purchase → store delivery → rating → dashboard; cancel → withdrawal → accountant decision + role refusals) |
| S055 + S012 (push notifier) + S026 (client auth) | 20/20 pass |
| Contract replay (S003, every active golden) + route gate (S005) | 110/110 pass (includes the re-recorded S-026 goldens, the S-026 delta and the new approved-additions fact) |
| Red demos R1–R3 (`evidence/red/`) | R1 verify 2 failing; R2 alias 1 failing (product page 404); R3 push 3 failing (cancel and status change answer 500); sources restored and rebuilt |
| Build `--no-incremental` / format | 0 warnings / clean |
| Full suite + coverage gate | this PR's CI |

Note: one local S-049 replay failed once with a MySQL command timeout during migrations (Docker shared with a parallel S-021 run); it passed on the next two runs — environmental, not a contract difference.

## Goldens
`S-026/client-auth/register-verify-login` held a step (#12) recording Laravel's 404 for the app's verify body. That step moved to its own scenario `verify-without-phone-code`; **both scenarios were re-recorded from Laravel** (`tools/Ewan.GoldenRecorder --scenario`). No recorded response was edited. `deltas/S-026.json`: status 404→200, body `status` fail→success, `message`.

## Manual QC suite (`docs/qc/`, qc-test-plan)
45 smoke + 1,452 functional cases (client app, provider portal, admin portal by module, role matrix), coverage matrix over S-016…S-054, R-03/R-04, FE-1…FE-30 and every .NET route (5 routes without a case: four unused own-product variants and `/health`). Written from code; not yet executed by a tester.

### Findings triage (123 in `docs/qc/README.md`)
- **Fixed here:** F100 (= Q2). Q1 and Q3 were found by the flow suites.
- **Fixed by its own story:** F410/F315 sliders → S-021 (PR #59).
- **Backend bugs proposed as follow-up stories (owner to prioritise):** F200 provider reset-password digit rule vs 9-digit Saudi phones; F104 phone change/contact same rule; F212 store phone rule mismatch; F201 a client account can complete provider registration; F214 provider product details looks up an unscoped listing id; F107 filtered product pagination drops filters; F311 staff notifications not scoped to the owner; F406 `min_provider_wallet` rule `max:0`; F412 main-category delete has no in-use guard; F413/F414 category/feature search; F403/F404 raw or wrong-language messages; F122 `contributor/fcm_update` alias.
- **Money / escalations (owner):** F114 Tap payments not verified (E1); F129 top-up limits checked after the charge; F125 free-shipping threshold not applied at checkout.
- **Front-end (handoff, not ours):** F300/F301/F303/F500 role-aware admin UI; F108 `linkss` pagination typo; F101 email login sends no email; F305 logout on 403.
- **Gaps by design / no screen:** listed in the coverage matrix.

## Decisions taken for the owner (please review)
1. Q1–Q3 fixed under rev 4 "fix bugs": each turns a 404/500 the apps already hit into the success they expect (FE-31).
2. Browser E2E (`qc-playwright-runner`) deferred until R-05 provides a deployed environment (spec decision 4).
