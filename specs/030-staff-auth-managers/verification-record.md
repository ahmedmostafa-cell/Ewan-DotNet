# Verification Record: S-030 — staff auth, profile, managers

**Date:** 2026-12-06 · **Branch:** `p14-staff-auth` · **Verifier:** Claude (approach A; the owner was away, and the decisions below were taken on their behalf)

## Evidence
| Gate | Result |
|---|---|
| `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| `dotnet format --verify-no-changes` | clean |
| Full suite `dotnet test --solution Ewan.sln --coverage` (sequential) | **1442/1442 passed**, 0 skipped |
| Coverage gate (full run) | FAIL on one branch: `StaffHandlers` line 298 (non-numeric `role_id` → `exists` false). It was only reached by goldens (contract module), and the gate counts the best single module per line. |
| Fix | Integration step `role_id = "admin"` → 422 `role_id`. Re-run `--filter-trait Category=S030` with coverage: 7/7 passed; `StaffHandlers` 301 lines, **0 line/branch gaps** in the integration module alone. No production code changed after the full run. |
| S-030 golden replays (4 scenarios, recorded from Laravel) | passed (inside the full run) |
| Red demos R1–R4 (`evidence/red/`) | each failed as intended, then restored |

## Decisions taken for the owner (please review)
1. `user_type`: the superadmin role prints `superadmin`, otherwise `admin`.
2. The superadmin prints `role: null`; the menu/permission routes answer as without a role (Laravel parity).
3. The managers keyword filter is grouped, so clients and providers no longer leak into the list (privacy fix, same shape).
4. The superadmin role cannot be given as a manager `role_id` (422).
5. A phone collision on the stricter unique index answers Laravel's own 422 `not_registered_try_again`.
6. Manager delete is a soft delete (as in S-027).

## Frontend impact
None: same URLs, fields and shapes.
