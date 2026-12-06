# Verification Record: S-031 — roles and permissions CRUD

**Date:** 2026-12-06 · **Branch:** `p15-roles-permissions` · **Verifier:** Claude (approach A; decisions taken on the owner's behalf while they were away)

## Evidence
| Gate | Result |
|---|---|
| `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| `dotnet format --verify-no-changes` | clean |
| Full suite (sequential, with coverage) | **1447/1447 passed** |
| Coverage gate (full run) | FAIL: `AccessHandlers` lines 261 and 274–276. The permission update with an icon value, and an update adding missing translations, were reached only by the goldens (contract module). |
| Fix | The integration bulk test now updates a title-less permission with an icon, then with `icon: null`. Re-run `--filter-trait Category=S031` with coverage: 3/3 passed, and lines 261/274–276 are fully covered in the integration module. The only lines not covered by integration (168–172, the not-paginated list) were already fully covered by the contract module in the full run. No production code changed after the full run. |
| S-031 golden replays (`roles`, `permissions`, recorded from Laravel) | passed |
| Red demos R1–R4 (`evidence/red/`) | each failed as intended, then restored |

## Decisions taken for the owner (please review)
1. The superadmin role is hidden from the role routes (404). Laravel has no such role, and editing it would be a privilege-escalation path.
2. A repeated `permission_ids` entry links once.
3. `back_route_name` must be unique (taken or repeated → 422 "has already been taken"). The R-03 gate maps each route to one permission.
4. Deleting a permission removes its role links (as Laravel's cascade did); the roles stay.

## Frontend impact
None: same URLs, fields and shapes. Decision 3 adds a validation error only for duplicate route names.
