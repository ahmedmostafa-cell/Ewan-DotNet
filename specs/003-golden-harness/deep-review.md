# Deep Review — S-003 Golden-Contract Harness

> **SELF-REVIEW** (owner-chosen loop approach A). Findings verified against the code and command output.

Reviewed: branch `003-golden-harness` vs `main`. Profile `dotnet-efcore` + `base`. Graph: not configured. Guard passes inline.

## A. Executive verdict
**PASS WITH RISKS** — recorder, normaliser, comparer, deltas and replay work end-to-end (3 goldens recorded from the production Laravel image; `/health` replays green with a registered delta; 140/140; harness at 100%); two success criteria are not yet proven.

## B. Findings
Issue 1: [MEDIUM] spec SC-002 — reproducibility ("two recordings normalise identically") never demonstrated; each scenario was recorded once — Re-run the recorder for all scenarios and confirm `git diff` shows only the `recordedAtUtc` metadata (or nothing).
Issue 2: [MEDIUM] spec SC-003 — push capture not proven inside the recorder: no notifying route can run on the minimal seed; only a manual curl probe of the echo image was done — Carry explicitly: add to design §6.1 S-012 ("prove push/SMS capture with a recorded golden of a notifying route on the S-004 seed, and the .NET capture side") and to verification-record as an open item.
Issue 3: [LOW] `specs/001-solution-scaffold/contracts/health.md` — states Laravel sends `Content-Type: text/plain`; the recording shows nginx actually sends two values (`application/octet-stream, text/plain`) — Correct the contract note and point to delta `deltas/S-003.json`. [via docs-guard, Rule 1]
Issue 4: [LOW] `tools/Ewan.GoldenRecorder` is outside the coverage gate (needs Docker + a Laravel checkout + network) — Document in plan.md that the recorder is verified by its recorded output (goldens) and by the replay, not by unit coverage.

## C. Coverage validation
✓ FR-001…FR-008 implemented · ✓ FR-009 (health replayed; S-016 goldens recorded + pending) · ✗ SC-002 (Issue 1) · ✗ SC-003 (Issue 2) · ✓ SC-001, SC-004 (6 red demos)

## D. Architecture drift
| Intended | Actual | Verdict |
|---|---|---|
| Shared harness for record + replay | `Ewan.Golden` used by recorder and `Ewan.ContractTests` | ✓ |
| Exact production Laravel | Image built from `git archive origin/release` with its own Dockerfile | ✓ |
| No real outbound calls | Capture service aliased as FCM/OAuth/OurSMS on a private network | ✓ (proof → Issue 2) |
| Canonical comparison | Key order, number text, types, nulls compared; escaping style ignored | ✓ |

## E. Missing work
None beyond Issues 1–2.

## F. Risk summary
Contract: the harness is now the proof mechanism for every route story — its own logic is gated at 100%. Process: recording needs Docker + a Laravel checkout (developer tool by design).

## IMPLEMENTATION FIX TASK
```
IMPLEMENTATION FIX TASK

Story: S-003

Fix the following issues (ALL severities — CRITICAL → LOW):

1. [MEDIUM] Re-run tools/Ewan.GoldenRecorder for all scenarios; verify the goldens are unchanged except metadata; record in verification-record.md (SC-002).
2. [MEDIUM] Add the push/SMS capture proof to design §6.1 S-012 scope; record SC-003 as carried in verification-record.md.
3. [LOW] specs/001-solution-scaffold/contracts/health.md — correct the Content-Type note (nginx double header) and reference deltas/S-003.json.
4. [LOW] specs/003-golden-harness/plan.md — note that the recorder is verified by its outputs and the replay, not by unit coverage.

Rules:
- Follow spec.md exactly
- Do NOT introduce new abstractions
- Modify only the affected files listed above
- Re-run the project's test command after fixes to confirm green
- Preserve architecture boundaries
```
