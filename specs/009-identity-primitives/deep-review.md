# Deep Review — S-009 Identity Primitives
> **SELF-REVIEW** (loop approach A).
## A. Verdict
**PASS WITH RISKS** — parity proven byte-for-byte and by a live container replacement; risks are deployment configuration.
## B. Findings
Issue 1: [MEDIUM] Mis-set `Laravel:RedisPrefix`/`CachePrefix`/`CacheDatabase` would silently split the blacklist between runtimes; an empty `JwtSecret` fails only on first use — Add to design: S-013 startup check (secret present, prefixes equal Laravel's resolved values) and S-015 confirmation of production APP_NAME/REDIS_PREFIX/CACHE_PREFIX.
Issue 2: [LOW] User-type guards not ported (dead in Laravel) — documented in spec/plan; any server-side type check is an owner escalation.
Issue 3: [LOW] Non-numeric `sub` cast semantics not reproduced — documented (secret holders only).
Issue 4: [LOW] Probe secret incident — documented in verification record; probe hardened.
## C. Coverage validation
✓ spec FR-001…FR-006 · ✓ tasks T001–T008 · ✓ design D10/D11/D27/§5.4/§8
## IMPLEMENTATION FIX TASK
```
IMPLEMENTATION FIX TASK

Story: S-009

Fix the following issues (ALL severities — CRITICAL → LOW):

1. [MEDIUM] docs/superpowers/specs/2026-12-04-ewan-dotnet-backend-design.md §6.1 S-013 and S-015 rows — add the identity configuration startup check and production prefix confirmation.
2. [LOW] specs/009-identity-primitives/plan.md — user-type guards not ported (done).
3. [LOW] specs/009-identity-primitives/plan.md — non-numeric sub accepted difference (done).
4. [LOW] specs/009-identity-primitives/verification-record.md — probe incident recorded (done).

Rules:
- Follow spec.md exactly
- Do NOT introduce new abstractions
- Modify only the affected files listed above
- Re-run the project's test command after fixes to confirm green
- Preserve architecture boundaries
```
