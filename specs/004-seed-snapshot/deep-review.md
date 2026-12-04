# Deep Review — S-004 Seed Snapshot & Shared Test Database

> **SELF-REVIEW** (owner-chosen loop approach A). Verified against code and command output.

## A. Executive verdict
**PASS WITH RISKS** — seed loads strictly (76/79 tables), production Laravel accepts it (login 200, token valid), overlays and the shared container work (153/153, 107 classes at 100%); 3 low/medium findings.

## B. Findings
Issue 1: [MEDIUM] `Seeds/full.sql` notifications — the `data` JSON layouts of the 3 seeded notification rows were authored from analysis 06 §4, not produced by Laravel; a golden that *reads* them (S-051) could encode a layout Laravel never writes — Mark them illustrative in the seed header and add to design S-051 scope: "record notifications created by Laravel actions (not seeded rows) for read-side goldens".
Issue 2: [LOW] `tests/Ewan.Golden/SharedMySql.cs` — container cleanup relies on the Testcontainers resource reaper; with Ryuk disabled (`TESTCONTAINERS_RYUK_DISABLED=true`) the container would leak — Document in the class remarks and in `docs/STORY-LOOP.md` §4.
Issue 3: [LOW] Recorded finding not yet routed: Laravel's client login sets `users.locale` to NULL when the request has no `locale` (golden `S-026/client-login/login-phone-ok`) — Add to the S-026 row as a reproduce-exactly quirk.

## C. Coverage validation
✓ FR-001…FR-005, SC-001…SC-004 (SeedSnapshotTests, SharedDatabaseResetTests, golden login).

## D. Drift
| Intended | Actual | Verdict |
|---|---|---|
| D17 one container per run + Respawn per class | `SharedMySql` + serialised collections; 72 s full suite | ✓ (S-002 deviation closed) |
| No production data (§10) | Hand-built; test-only password | ✓ |

## E. Missing work
None.

## F. Risks
Seed realism is representative, not exhaustive; route stories extend it via scenario setup or overlays.

## IMPLEMENTATION FIX TASK
```
IMPLEMENTATION FIX TASK

Story: S-004

Fix the following issues (ALL severities — CRITICAL → LOW):

1. [MEDIUM] Seeds/full.sql header: notification data layouts are illustrative; design §6.1 S-051 row: read-side goldens must use notifications created by recorded Laravel actions.
2. [LOW] SharedMySql remarks + docs/STORY-LOOP.md §4: cleanup relies on the Testcontainers resource reaper; do not disable Ryuk.
3. [LOW] Design §6.1 S-026 row: reproduce "login sets users.locale to NULL when no locale is sent" (golden login-phone-ok).

Rules:
- Follow spec.md exactly
- Do NOT introduce new abstractions
- Modify only the affected files listed above
- Re-run the project's test command after fixes to confirm green
- Preserve architecture boundaries
```
