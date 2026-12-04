# Deep Review — S-012 Side-Effect Services
> **SELF-REVIEW** (loop approach A).
## A. Verdict
**PASS WITH RISKS** — parity proven on both sides of the capture; configuration and layering risks routed.
## B. Findings
Issue 1: [HIGH] Laravel's `send_sms()` falls back to an SMS credential in its source when SMS_TOKEN is unset; production may rely on it, and the credential is exposed in the repository — Add to design S-015: confirm SMS_TOKEN in production env; recommend the owner rotate the source token (Laravel code is not modified by this programme).
Issue 2: [MEDIUM] Notification data needs PHP json_encode in Application while PhpJson/PhpMap live in API — Add design note: the first notifying route story moves them to Application.
Issue 3: [LOW] OAuth token per send (Laravel behaviour) — accepted, recorded in plan.
## C. Coverage validation
✓ spec FR-001…FR-005 · ✓ tasks T001–T007 · ✓ design rule 34, S-003 SC-003 carry-over closed
## IMPLEMENTATION FIX TASK
```
IMPLEMENTATION FIX TASK

Story: S-012

Fix the following issues (ALL severities — CRITICAL → LOW):

1. [HIGH] docs/superpowers/specs/2026-12-04-ewan-dotnet-backend-design.md §6.1 S-015 row — confirm SMS_TOKEN; owner to rotate the token present in Laravel's source.
2. [MEDIUM] design §6.1 (first notifying route story note) — move PhpMap/PhpJson/Php to Application.
3. [LOW] specs/012-side-effects/plan.md — OAuth per send accepted (done).

Rules:
- Follow spec.md exactly
- Do NOT introduce new abstractions
- Modify only the affected files listed above
- Re-run the project's test command after fixes to confirm green
- Preserve architecture boundaries
```
