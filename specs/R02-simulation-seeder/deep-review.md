# Deep Review: R-02 Simulation Seeder

> **SELF-REVIEW** (loop approach A). Artifacts (spec → analysis) were written **before** the code this time.

## A. Verdict
**PASS** — one MEDIUM gap fixed on the branch; LOW items accepted.

## B. Findings
Issue 1: [MEDIUM] `tests/Ewan.IntegrationTests/Seeding/SeederTests.cs` — `seed`'s refusal of a non-empty database
(FR-002) was only shown by a manual run — **fixed**: asserted in `SeederDeterminismTests`.
Issue 2: [MEDIUM] draft defects caught before the first build: refunds/wallet transactions referenced unsaved ids
through a non-existent navigation; listing map used a temporary key; leaf categories iterated from a dictionary;
`paid` set after the first save (lost the lifecycle `updated_at`) — **fixed** (payments saved before refunds; ordered
list; status set before save).
Issue 3: [LOW] only WELCOME10 has redemptions; VIP50/NEW15/STYLE20 exist (all audiences present) but are unused —
accepted: the coupon features (F-08) will seed redemptions when their rules exist.
Issue 4: [LOW] large scale saves per checkout (~3 round trips each); medium measured at 88 s — accepted for a dev tool.
Issue 5: [LOW] every seeded account shares one bcrypt hash (deterministic salt from the seed) — accepted: documented
test-only password; never used outside simulation databases (guard refuses Production).

## C. Coverage
✓ spec FR-001…FR-008, SC-001…SC-004 · ✓ analysis A1–A4 applied (A3 OrderMath in Application under the 100% gate) ·
✓ constitution 2.0.0 (no endpoint change; tests on real MySQL; no secrets).

## D. Drift
| Intended | Actual | Verdict |
|---|---|---|
| plan: OrderMath in Seeding | `Ewan.Application/Orders/OrderMath.cs` | OK (analysis A3) |
| plan: replace TimestampInterceptor | interceptor keeps explicit insert times; seeder uses a fixed clock | OK (analysis A2) |

## E. Missing work
None. Permissions are seeded by R-03.

## F. Risks
Production: guard refuses `Production`; `reset` needs `--yes`; `seed` refuses non-empty DBs. Security: test-only
password printed by design. Scalability: dev tool only.

IMPLEMENTATION FIX TASK

Story: R-02

Fix the following issues: (none outstanding — issues 1–2 fixed on the branch; 3–5 accepted)
