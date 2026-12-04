# Deep Review — S-011 Shared Storage, File Parts, Image Pipeline
> **SELF-REVIEW** (loop approach A).
## A. Verdict
**PASS WITH RISKS** — parity proven on recorded corpora and live across runtimes; production disk choice unconfirmed.
## B. Findings
Issue 1: [HIGH] Production FILESYSTEM_DRIVER unknown — `local` would mean today's uploads are unreachable, `s3` would invalidate D25 — Add to design S-015: confirm FILESYSTEM_DRIVER/APP_URL/ASSET_URL; if `s3`, escalate to the owner before any storage-touching switch.
Issue 2: [LOW] Volume ownership/process user for .NET — S-013 combined image (already its scope; noted in plan).
Issue 3: [LOW] Resize-to-other-size not ported (no caller) — recorded in plan.
## C. Coverage validation
✓ spec FR-001…FR-005 · ✓ tasks T001–T007 · ✓ design D13/D25
## IMPLEMENTATION FIX TASK
```
IMPLEMENTATION FIX TASK

Story: S-011

Fix the following issues (ALL severities — CRITICAL → LOW):

1. [HIGH] docs/superpowers/specs/2026-12-04-ewan-dotnet-backend-design.md §6.1 S-015 row — confirm FILESYSTEM_DRIVER / APP_URL / ASSET_URL; s3 → owner escalation.
2. [LOW] specs/011-storage-images/plan.md — process user/ownership routed to S-013 (done).
3. [LOW] specs/011-storage-images/plan.md — resize not ported (done).

Rules:
- Follow spec.md exactly
- Do NOT introduce new abstractions
- Modify only the affected files listed above
- Re-run the project's test command after fixes to confirm green
- Preserve architecture boundaries
```
