# Deep Review — S-006 Compat Request Side
> **SELF-REVIEW** (loop approach A).
## A. Verdict
**PASS WITH RISKS** — parity proven against Laravel's own classes (type-exact), 413 golden green, 7 red demos; three items to route.
## B. Findings
Issue 1: [MEDIUM] `LaravelInputMiddleware` — invalid `_method` answers a provisional bare 404; Laravel renders SuspiciousOperationException through its handler — Keep matrix row `branch:S-008:invalid-method-override` (owner S-008) and record the Laravel golden there.
Issue 2: [LOW] `RequestInputReader` skips multipart **file** parts — S-011 must extend this same ordered reader (one declaration), not add a second multipart path — Add to design §6.1 S-011 row.
Issue 3: [LOW] Percent-decoding of invalid UTF-8 sequences: PHP keeps raw bytes, .NET yields U+FFFD — no consumer sends them (Flutter/Vue encode UTF-8) — Document as an accepted difference in plan.md.
## IMPLEMENTATION FIX TASK
```
IMPLEMENTATION FIX TASK

Story: S-006

Fix the following issues (ALL severities — CRITICAL → LOW):

1. [MEDIUM] Keep docs/traceability/matrix.json row branch:S-008:invalid-method-override (owner S-008); no code change in S-006.
2. [LOW] Design §6.1 S-011 row: "extend RequestInputReader's ordered multipart reader for files (single multipart path)".
3. [LOW] specs/006-compat-request/plan.md: record the invalid-UTF-8 percent-decoding difference as accepted.

Rules:
- Follow spec.md exactly
- Do NOT introduce new abstractions
- Modify only the affected files listed above
- Re-run the project's test command after fixes to confirm green
- Preserve architecture boundaries
```
