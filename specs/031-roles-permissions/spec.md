# Feature Specification: Roles and permissions CRUD (S-031)
**Branch**: `p15-roles-permissions` · **Created**: 2026-12-06 · **Input**: route manifest S-031 (12 routes), analysis `04-api-dashboard.md` §2.14 (Permissions, Roles).

## Context & ground-check (Laravel origin/release; .NET after S-030)
- `Role/RoleController`:
  - `index`: latest, 25 per page; `indexNotPaginated`.
  - Both use RoleResource `{id, name, permission[]}` with `message` before `status`.
  - `show`: TranslatedRoleResource `{id, permission[], ar{name}, en{name}}`.
  - `store` / `update` (RoleRequest: `permission_ids` required|array, `.*` exists, `ar/en.name` required|string|between:3,250). Store attaches; update syncs (validation before findOrFail). Raw-key messages.
  - `destroy`: findOrFail, then **always** 422 `{"status":"success","message":"dashboard/admin.role.has_users"}`.
- `Permission/PermissionController`:
  - `index`: categories having permissions, `paginate()` (15), PermissionsByCategoryResource, status before message.
  - `indexNotPaginated`: latest R-Permission.
  - `show` / `update` / `destroy` use implicit binding (404 before validation).
  - `store` (PermissionRequest):
    - One `Permission::create` per `front_route_names` entry, with no transaction.
    - An undefined index (`icons[i]`, `is_control_permissions[i]` (not validated), `titles[i]['ar']`, …) is a 500 after the earlier rows were saved.
    - A scalar `titles[i]` or locale entry adds no translation.
  - `update` (SinglePermissionRequest): back/front route names, `icon` nullable, flags `in:0,1`, `ar/en.title`.
- **.NET (exists vs missing)**:
  - Exists:
    - Roles (+ translations, `role_permissions`), permissions (+ translations, unique `back_route_name`) and categories.
    - The S-030 role/permission resources and views.
    - Catalog keys `role.*` / `permission.*`.
  - Missing: the 12 routes; the shared views (`AccessViews`); `IAppDb.RolePermissions`.
- **Scope: extend-only** (no migration).

## Clarifications (self-answered, loop policy — owner may revisit)
- Q: The superadmin is a role in the new schema; Laravel has no such role (S-030 decision 2). → **Decision 1:** the role routes neither list, show, edit nor delete-check it (404).
- Q: A repeated `permission_ids` entry attached twice in Laravel (pivot with its own id). → **Decision 2:** a role links a permission once (composite key).
- Q: Laravel allows duplicate `back_route_name`s; the R-03 gate maps each route to exactly one permission (unique index). → **Decision 3:** a taken or repeated back route name fails validation as `unique` ("has already been taken"). Laravel's own messages are unchanged.
- Q: Deleting a permission linked to roles. → The links go with it (Laravel's pivot cascades); the roles stay.

## Requirements
- FR-001: The 12 routes match Laravel's statuses, envelope key orders, resources and raw-key messages.
- FR-002: Bulk permission store reproduces Laravel's partial saves, its undefined-index 500s, scalar titles without translations, and tinyint flags (text stores 0).
- FR-003: Roles store attaches and update syncs; delete is always refused.
- FR-004: Decisions 1–3.

## Success criteria
- SC-001: S-031 goldens (recorded from Laravel) and every earlier replay pass.
- SC-002: The coverage gate is at 100%.
- SC-003: Red demos prove the hidden superadmin role, sync, partial saves and unique back routes.
