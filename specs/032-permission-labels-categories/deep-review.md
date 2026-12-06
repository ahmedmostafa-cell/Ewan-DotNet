# Deep Review: S-032 — permission labels and categories CRUD

**Reviewer:** Claude (self-review, approach A) · **Scope:** `PermissionCatalogFeatures.cs`, `PermissionCatalogEndpoints.cs`, `Program.cs`, goldens `S-032/access/*`, `PermissionCatalogEndpointTests`, FE-9.

## Ground-check
- 12 routes mapped with Laravel's URI templates on `MapDashboard().RequireLaravelAuth()`; the R-03 catalog gates them.
- No model change, so no migration.

## Findings
| ID | Severity | Finding | Status |
|---|---|---|---|
| D1 | HIGH | Laravel's cascade would wipe categories, permissions and role grants; on the new schema the restricted FK would 500. | Decision 1: 422 refusal (FE-9); integration + red R1/R2. |
| D2 | MEDIUM | `validated()` writes only sent keys: an update without `icon`/`key` must keep them, and a sent null must clear them. | `Has()` guards; integration + red R3; golden PATCH with `icon: null`. |
| D3 | MEDIUM | The category resource nests the label; a null branch would be unreachable (FK required). | The label is non-nullable in the view (no dead branch). |
| D4 | LOW | The not-paginated category list prints the label name in the request locale (`ar` golden step). | Separate printer; golden step 4. |
| D5 | LOW | Update validates before `findOrFail` (PUT 999999 with an empty body = 422, valid body = 404). | Matches Laravel; golden steps 13–14. |
| D6 | INFO | One integration run failed during verification. Cause: the red-demo script restores the sources but not the binaries, so a `--no-build` run used R3's mutated DLL. | Not a product defect. 8 clean re-runs passed; the gate rebuilds with `--no-incremental`. The red scripts now rebuild after restoring. |

**Verdict:** PASS once the full gate passes (see verification-record.md).
