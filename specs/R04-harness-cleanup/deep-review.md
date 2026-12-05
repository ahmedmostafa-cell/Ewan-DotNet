# Deep Review: R-04 Harness and Cleanup

> **SELF-REVIEW** (loop approach A). Artifacts written before the code.

## A. Verdict
**PASS** — findings fixed on the branch; LOW items accepted with the owner story named.

## B. Findings
Issue 1: [HIGH] The new schema keeps `devices.device_token` unique; the first draft of the side-effect test inserted a
duplicate token (DbUpdateException) — **fixed**: test arranges one device per token; the push service's in-memory
`Distinct` became dead code and was removed.
Issue 2: [HIGH] Traceability rows R05/R23/R35 pointed at the retired Laravel-protocol contract tests — **fixed**: R05/R23
now cite `RedisKeysTests` (own keys) beside their existing unit evidence; R35 keeps its guard evidence (the merge rule
moves to the identity login story, spec clarification 2). The resolver finds tests by file name, so `RedisKeysTests`
got its own file.
Issue 3: [MEDIUM] Shape mode would make data-dependent values silently pass, including `message`/`status` text the apps
show — **addressed by design**: `exactPaths` pins them; exact remains the default; comparer unit tests (4) cover keys,
kinds, nulls, empty arrays, exact paths, side effects and mode validation.
Issue 4: [MEDIUM] Replay seed overlays (`full+sms-on`, …) have no new-schema equivalent — **fail loudly**
(`NotSupportedException`) instead of silently using the base seed; spec FR-005 updated.
Issue 5: [LOW] `newId` normalisation can no longer prove the id is a row added in this step (no DB diff) — accepted:
it still requires a JSON number and correlates by value; DB effects belong to behaviour tests (rev 4 §2).
Issue 6: [LOW] Stale coexistence text in README, STORY-LOOP, constitution III and Dockerfile — **fixed** (constitution
2.0.1, wording only).

## C. Coverage validation
✓ spec.md FR-001…FR-008 · ✓ tasks T001–T015 · ✓ constitution 2.0.1 (III migrations only for `AppDbContext`; fence green)

## D. Drift
| Intended | Actual | Verdict |
|---|---|---|
| Recorder keeps legacy inputs | `LaravelTarget.ResetAsync(seed)` resolves SQL seeds itself; `SharedMySql`/`HarnessConnection` deleted (only .NET used them) | ✓ simpler than plan |
| Snapshots move to recorder | Deleted — golden no longer records DB/Redis on either side | ✓ |

## F. Risks
Production: none (local only). Security: deleted accounts' tokens now refused (FE-2). Scalability: replay `minimal`
recreates the schema per scenario (~seconds; acceptable at current golden count).

## IMPLEMENTATION FIX TASK
Story: R-04
Fix the following issues: (none — all findings fixed on the branch or accepted above)
