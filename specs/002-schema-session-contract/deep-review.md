# Deep Review — S-002 Provisional Schema of Record & DB Session Contract

> **SELF-REVIEW** (owner-chosen loop approach A): the same agent specified, implemented and reviews this story. Findings verified against the code and command output.

Reviewed: branch `002-schema-session-contract` (`85f2874..1c518d7`) vs `main`. Profile `dotnet-efcore` + `base`. Graph: not configured. Guard passes applied inline (attributed).

## A. Executive verdict

**PASS WITH RISKS** — all FRs/SCs implemented and proven (92/92, drift 0, 7/7 parity × 2 paths, 4 red demos); 5 findings, one MEDIUM claim left unverified.

## B. Findings

Issue 1: [MEDIUM] `specs/002-schema-session-contract/spec.md` SC-004 / verification-record — "the regeneration script reproduces the schema file byte-identically" was never run: the file was produced by hand-issued commands, then the script was written — Run `tools/schema/regenerate-provisional-schema.sh` against the Laravel checkout and diff its output with `db/schema/ewan-schema.provisional.sql`; record the result (fix the script if it differs).

Issue 2: [LOW] `src/Ewan.Infrastructure/Ewan.Infrastructure.csproj` — `Dapper` re-added but no code uses it (S-001 removed it for the same reason; the factory returns `DbConnection`, Dapper arrives with the first registered raw query) — Remove the reference; fix plan.md/tasks.md T003/T013 wording ("via the factory (Dapper)" → "via the factory"). [via clean-code-guard, dead dependency]

Issue 3: [LOW] `specs/002-schema-session-contract/tasks.md` T012 — says the probe uses "emulated prepares as Laravel default"; Laravel sets `PDO::ATTR_EMULATE_PREPARES => false` and the probe does the same — Correct the text. [via docs-guard, Rule 1]

Issue 4: [LOW] `tests/Ewan.IntegrationTests/Persistence/*Tests.cs` — each of the 5 classes takes its own `IClassFixture<SchemaDatabaseFixture>`, i.e. 5 MySQL containers per run; design D17 specifies one container per run with a Respawn reset per class. Acceptable at this size, but it will not scale to ~50 stories of integration tests — Record the deviation in plan.md and move the shared-container + Respawn work into S-004's scope (design §6.1 row S-004), where the seed snapshot that Respawn must reload is built.

Issue 5: [LOW] `specs/002-schema-session-contract/evidence/red/RD-1.txt` — title says "Mapped column renamed" but the mutation renames the table mapping — Correct the evidence title to match the mutation.

## C. Coverage validation
✓ spec.md — FR-001…FR-009, SC-001…SC-003, SC-005 proven; SC-004 → Issue 1
✓ tasks.md — T001…T016 done (T003/T012/T013 wording → Issues 2, 3)
✓ design D3, D4, D7, D24, D28 · constitution III (no DDL outside db/schema + fixtures; fence green), VII (one applier for EF and raw SQL)

## D. Architecture drift report
| Intended | Actual | Verdict |
|---|---|---|
| Entities in Domain, mapping in Infrastructure (D6) | 79 entities in Domain (no EF dependency), context + fluent mapping in Infrastructure | ✓ |
| Domain free of infrastructure libs | Domain → NetTopologySuite (geometry only) | Justified (plan clarification) |
| One declaration of D28 (options + session) | `LaravelConnectionOptions`, `LaravelSessionApplier` used by interceptor and factory | ✓ |
| D17 one container per run + Respawn | One container per test class | Deviation → Issue 4 |
| Raw SQL via Dapper (D24) | Factory ready; no raw query yet | ✓ (Dapper reference premature → Issue 2) |

## E. Missing work
None (Issue 1 is an unverified claim, not missing code).

## F. Risk summary
- Production: none (no route uses the context yet).
- Data: provisional schema may differ from production (D4) — gated by S-015.
- Behavioural: emoji truncation is reproduced deliberately (parity) and recorded as a post-port decision.
- Test scalability: per-class containers (Issue 4).

## IMPLEMENTATION FIX TASK

```
IMPLEMENTATION FIX TASK

Story: S-002

Fix the following issues (ALL severities — CRITICAL → LOW):

1. [MEDIUM] Run tools/schema/regenerate-provisional-schema.sh against D:\Ewan-Laravel\Ewan-Laravel and diff with db/schema/ewan-schema.provisional.sql; fix the script until identical; record the run in verification-record.md (SC-004).
2. [LOW] Remove the Dapper PackageReference from src/Ewan.Infrastructure/Ewan.Infrastructure.csproj (keep the central PackageVersion); fix plan.md / tasks.md T003 and T013 wording.
3. [LOW] tasks.md T012 — "emulated prepares" → "EMULATE_PREPARES false (Laravel default)".
4. [LOW] Record the per-class-container deviation in plan.md; add "shared MySQL container per run + Respawn reset per test class (D17)" to the S-004 row of the design backlog.
5. [LOW] evidence/red/RD-1.txt title — "table mapping renamed (districts → districts_x)".

Rules:
- Follow spec.md exactly
- Do NOT introduce new abstractions
- Modify only the affected files listed above
- Re-run the project's test command after fixes to confirm green
- Preserve architecture boundaries
```
