# Deep Review: S-019 Content Pages

> **SELF-REVIEW** (loop approach A). Design follows S-016 (Codex SIGN-OFF); new: one table for three Laravel models.

## A. Verdict
**PASS** — findings fixed on the branch.

## B. Findings
Issue 1: [HIGH] Ids are shared across kinds in `content_blocks`; every query filters by type, so `/terms/{id}` of an
about block is a 404 (US2 test per kind).
Issue 2: [HIGH] `content_block_translations.slug` was missing — additive migration `ContentSlugs` (one nullable
column; SQL read).
Issue 3: [MEDIUM] Laravel's `update` calls `findOrFail` inside its `try/catch(Exception)`, so a missing id is a **422**
failure body, not a 404 (recorded) — reproduced; `show`/`destroy` stay 404.
Issue 4: [MEDIUM] Recorded `images` is `[]` (Laravel's seed has no media) vs our object — PHP encodes an empty map as
`[]`; the shape comparer now treats an empty array as matching an object (unit-tested), not a delta.
Issue 5: [MEDIUM] Per-kind resource differences (About full resource has no `image`; Term's `image` raw; About/Privacy
simple `image` cast to string; only About requires `desc`) are table-driven and each is asserted.
Issue 6: [LOW] Scenario ids differ between schemas — the harness now captures through arrays (`data.0.id`).
Issue 7: [LOW] A failed post-commit file delete is logged; the request still succeeds (handler test with an
undeletable disk, logger enabled and disabled).

## C. Coverage validation
✓ spec FR-001…FR-006 · ✓ tasks T001–T006

## IMPLEMENTATION FIX TASK
Story: S-019
Fix the following issues: (none — all findings fixed on the branch)
