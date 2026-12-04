# Deep Review — S-010 Shared Rate Limiter
> **SELF-REVIEW** (loop approach A).
## A. Verdict
**PASS WITH RISKS** — parity proven live and on recorded corpora; one deployment-time risk routed to S-013.
## B. Findings
Issue 1: [MEDIUM] Behind the D25 gateway, REMOTE_ADDR is the gateway: with `TRUSTED_PROXIES` unset every anonymous client would share one 60/min bucket — Add to design S-013: set `TRUSTED_PROXIES` / `Laravel:TrustedProxies` to the gateway hop(s) (+ Railway edge range from S-015) and verify with a two-client test before the first flip.
Issue 2: [LOW] Shadow traffic must not count — already design §8/S-013; filter will need a shadow bypass there.
Issue 3: [LOW] throttle-61 golden pending until S-016 — recorded in plan.
## C. Coverage validation
✓ spec FR-001…FR-005 · ✓ tasks T001–T007 · ✓ design D26/§5.4/§8
## IMPLEMENTATION FIX TASK
```
IMPLEMENTATION FIX TASK

Story: S-010

Fix the following issues (ALL severities — CRITICAL → LOW):

1. [MEDIUM] docs/superpowers/specs/2026-12-04-ewan-dotnet-backend-design.md §6.1 S-013 row — TRUSTED_PROXIES must be set at the combined-image deployment, verified with a two-client test.
2. [LOW] (S-013 scope) shadow bypass for the throttle filter — noted in plan.
3. [LOW] specs/010-rate-limiter/plan.md — throttle-61 golden pending S-016 (done).

Rules:
- Follow spec.md exactly
- Do NOT introduce new abstractions
- Modify only the affected files listed above
- Re-run the project's test command after fixes to confirm green
- Preserve architecture boundaries
```
