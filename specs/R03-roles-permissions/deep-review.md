# Deep Review: R-03 Roles & Permissions

> **SELF-REVIEW** (loop approach A). Artifacts written before the code.

## A. Verdict
**PASS** — findings fixed on the branch; LOW items accepted.

## B. Findings
Issue 1: [HIGH] catalog rule mis-keyed three routes found by reviewing the generated list: `WalletController` (no
resource actions → `charge.update` / `transactions.index`), `managers/{manager}/active` (a GET that toggles status →
needs `update`), `POST notifications` (sends a push to all users — not self-service) — **fixed** with explicit
overrides in the generator; unit cases added.
Issue 2: [MEDIUM] R-01 test `Migrations_apply_cleanly_and_match_the_model` assumed a single migration — **fixed**:
applied list must equal the assembly's migrations.
Issue 3: [MEDIUM] integration test leaked a DbContext through a helper — **fixed** (owned and disposed by the test).
Issue 4: [LOW] identity still resolves the user from the legacy table while staff facts come from the new schema (same
id) — accepted: R-04 moves identity to the new schema.
Issue 5: [LOW] lookup relies on Phase P endpoints using Laravel's exact URI templates — accepted: the route-table gate
already requires it; catalog fence covers 199/199.

## C. Coverage
✓ spec FR-001…FR-006, SC-001…SC-005 · ✓ analysis A1–A5 · ✓ constitution 2.0.0 (I: refusals are an approved visible
change with handoff FE-1; III: new migration `PermissionKeys`, SQL read — rename, no data loss).

## D. Drift
| Intended | Actual | Verdict |
|---|---|---|
| plan: filter calls LaravelAuth + directory | thin filter → Application `DashboardGate` (testable, 100% gate) | OK |

## E. Missing work
None. Ported dashboard endpoints must be mapped with `MapDashboard()` (Phase P).

## F. Risks
Security: closes the "app token on admin API" hole; fail-closed on unmapped routes. UX: menus still show pages the
role cannot use until the admin adopts FE-1's optional improvement.

IMPLEMENTATION FIX TASK

Story: R-03

Fix the following issues: (none outstanding — issues 1–3 fixed on the branch; 4–5 accepted)
