# Deep Review — S-008 Compat Errors + Localization
> **SELF-REVIEW** (loop approach A).
## A. Verdict
**PASS WITH RISKS** — goldens replay (one sanctioned D9 delta), 405/405 validation cases, 7 red demos; four accepted differences recorded.
## B. Findings
Issue 1: [MEDIUM] Validation rule evaluation not yet shared — risk that route stories re-implement Laravel rule semantics inconsistently — Add a design note under D9: the first FormRequest story (S-026) introduces a shared Laravel-rule evaluator over rule strings; later stories reuse it.
Issue 2: [LOW] Wrong verb on a case-mismatched path → 403 vs Laravel 404 (405 rejection endpoint has no pattern) — Recorded as accepted in plan.md (no consumer sends wrong-case paths).
Issue 3: [LOW] `/health` non-GET verbs differ from nginx — Recorded as accepted in plan.md.
Issue 4: [LOW] Locale containing `/` or `\` — .NET renders English, Laravel 500s; no golden yet — plan.md notes the delta is registered by the first route golden that exercises it.
## C. Coverage validation
✓ spec.md FR-001…FR-006 · ✓ tasks.md T001–T008 · ✓ design D9/D12 (D9 implementation note added)
## IMPLEMENTATION FIX TASK
```
IMPLEMENTATION FIX TASK

Story: S-008

Fix the following issues (ALL severities — CRITICAL → LOW):

1. [MEDIUM] docs/superpowers/specs/2026-12-04-ewan-dotnet-backend-design.md D9 — add the shared rule-evaluator note (first FormRequest story S-026).
2. [LOW] specs/008-compat-errors/plan.md — wrong-verb/case edge accepted (done).
3. [LOW] specs/008-compat-errors/plan.md — /health verbs accepted (done).
4. [LOW] specs/008-compat-errors/plan.md — locale-with-slash delta owner noted (done).

Rules:
- Follow spec.md exactly
- Do NOT introduce new abstractions
- Modify only the affected files listed above
- Re-run the project's test command after fixes to confirm green
- Preserve architecture boundaries
```
