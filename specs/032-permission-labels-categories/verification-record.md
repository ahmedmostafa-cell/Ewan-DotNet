# Verification Record: S-032 — permission labels and categories CRUD

**Date:** 2026-12-06 · **Branch:** `p16-permission-catalog` · **Verifier:** Claude (approach A; decisions taken on the owner's behalf while they were away)

## Evidence
| Gate | Result |
|---|---|
| `dotnet format --verify-no-changes` | clean |
| `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| Full suite (sequential, with coverage) | 1449/1451. The 2 failures were environmental and both pass when re-run alone (below). |
| ↳ `GoldenReplayTests.Every_scenario_has_a_recorded_golden…` | Saw the next story's (S-033) scenario file mid-recording, before its golden was written. Re-run alone: **passed**. Not part of this change. |
| ↳ `SeederDeterminismTests.The_same_seed_reproduces_the_same_database` | MySQL command timeout during fixture start, while a parallel golden recording loaded the machine. Re-run alone: **passed**. |
| **Coverage gate** | **PASS — 360 classes at 100% line and branch** |
| S-032 golden replays (`labels`, `categories`, recorded from Laravel) | passed |
| Integration `Category=S032` | 2/2 (plus 8 clean repeat runs; see deep-review D6 for the one red-demo artefact) |
| Red demos R1–R3 (`evidence/red/`) | each failed as intended, then restored |

## Decisions taken for the owner (please review)
1. Deleting a label that still has categories, or a category that still has permissions, is refused (422 `fail`). Laravel cascaded away the categories, permissions and role grants. Handoff FE-9.
2. A new label/category goes last in the side bar order.

## Frontend impact
FE-9 (no change required; the existing error toast shows).
