# Deep Review: S-031 — roles and permissions CRUD

**Reviewer:** Claude (self-review, approach A) · **Scope:** `AccessFeatures.cs`, `AccessEndpoints.cs`, `IAppDb.RolePermissions`, `Program.cs`, goldens `S-031/access/*`, `AccessEndpointTests`.

## Ground-check
- 12 routes mapped with Laravel's URI templates on `MapDashboard().RequireLaravelAuth()`. The R-03 catalog already gates them (`role.*`, `permission.*`).
- No model change, so no migration.

## Findings
| ID | Severity | Finding | Status |
|---|---|---|---|
| D1 | HIGH | Without decision 1, the superadmin role is listed, editable and assignable through `PUT /role/{id}` (privilege escalation via the role editor). | Fixed: `Roles()` excludes it; 404 on show, update and delete. Integration + red R1. |
| D2 | HIGH | Duplicate `back_route_name` hits the unique index (500, with partial rows saved). | Fixed: decision 3 validation (store `back_route_names.*`, update `back_route_name` ignoring itself). Integration + red R4. |
| D3 | MEDIUM | Role update must sync (detach missing ids). | Implemented with `RemoveAll`; integration + red R2. |
| D4 | MEDIUM | Bulk store must save row by row, so an undefined index is a 500 after earlier rows are saved (Laravel parity). | Implemented; integration + red R3; golden step 8 (missing `is_control_permissions`) = 500. |
| D5 | MEDIUM | A permission delete fails on the restricted `role_permissions` FK. | Links deleted first (`ExecuteDeleteAsync`); integration. |
| D6 | LOW | Update looks the role up after validating, while the permission routes bind first. | Both match Laravel (RoleController `findOrFail` after FormRequest; Permission uses implicit binding). Golden steps 11–12 / integration 999999. |
| D7 | LOW | CA1711: the `*Permission` request names. | Renamed `*PermissionRow`. |
| D8 | INFO | `AccessResources` duplicates the S-030 staff role/permission printers. | Kept separate to leave the merged S-030 files untouched; the consolidation is noted for S-055 cleanup. |

**Verdict:** PASS once the full gate passes (see verification-record.md).
