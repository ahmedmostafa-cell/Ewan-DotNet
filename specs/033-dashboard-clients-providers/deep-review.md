# Deep Review: S-033 — dashboard clients and providers

**Reviewer:** Claude (self-review, approach A) · **Scope:** `DashboardPeopleFeatures.cs`, `DashboardPeopleEndpoints.cs`, `Program.cs`, manifest + matrix owner moves, goldens `S-033/people/*`, `DashboardPeopleEndpointTests`.

## Ground-check
- 10 routes mapped on `MapDashboard().RequireLaravelAuth()`; the 6 moved routes are now owned by S-034/S-044/S-045 in both the manifest and the matrix (the matrix/manifest consistency test enforces this).
- No model change, so no migration.

## Findings
| ID | Severity | Finding | Status |
|---|---|---|---|
| D1 | HIGH | Porting ProviderResource/OrderResource here would duplicate S-034/S-044/S-045 and print unported product/order shapes. | Decision 1 (owner moves). |
| D2 | MEDIUM | The client phone `unique` rule uses the SENT phone code (`''` when absent), while the account keeps its stored code, so a rule-passing update can hit the live phone index. | Answers Laravel's caught 422 (`DbUpdateException`); integration test `An_update_the_rules_pass_but_the_live_phone_index_refuses…`. |
| D3 | MEDIUM | A partial update nulled the location fields (Laravel). | Decision 2; red R1. |
| D4 | MEDIUM | The avatar upload was dropped (Laravel). | Decision 3 (stored, old file deleted); red R2. |
| D5 | MEDIUM | `delete_provider_category` on one table must not remove chosen sub-categories. | Root rows only; red R3. |
| D6 | LOW | `meta.total` is seed-dependent in the provider lists. | Removed from that scenario's exact paths; the scenario was re-recorded from Laravel. |
| D7 | LOW | The keyword filter must stay grouped (S-030 decision 3 pattern). | Grouped; red R4. |

**Verdict:** PASS once the full gate passes (see verification-record.md).
