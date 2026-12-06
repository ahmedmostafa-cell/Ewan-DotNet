# Feature Specification: Permission labels and categories CRUD (S-032)
**Branch**: `p16-permission-catalog` · **Created**: 2026-12-06 · **Input**: route manifest S-032 (12 routes), analysis `04-api-dashboard.md` §2.14.

## Context & ground-check (Laravel origin/release)
- `PermissionLabelController` / `PermissionCategoryController`:
  - `index`: `latest()->paginate(25)`, `message` before `status`.
  - `show`: `findOrFail`; envelope `data, status, message`.
  - `indexNotPaginated`: `latest()->get()`.
  - `store` / `update`: `$request->validated()`, so only sent keys are written. Update validates first, then `findOrFail`.
  - `destroy`: hard delete. Messages are raw keys (`dashboard/admin.PermissionLabel.created`, …).
- Requests:
  - Labels: `icon`, `key` nullable|string; `ar/en.name` required|string|between:3,250.
  - Categories: the label rules plus `permission_label_id` required|exists.
- Resources:
  - Label `{id, key, icon, created_at Y-m-d, ar{name}, en{name}}`.
  - Category `{id, key, icon, permission_label: <label resource>, created_at, ar, en}`.
  - Category-with-permissions (not-paginated list): `permission_label` = label name in the request locale, plus `permissions` (R-Permission).
- The DB cascades: label → categories → permissions → role links.
- **.NET (exists vs missing)**:
  - Exists: labels and categories with translations and `ordering` (side bar), `IAppDb` sets, `AccessViews`, `AccessResources.Permission` (S-031).
  - Missing: the 12 routes.
- **Scope: extend-only** (no migration).

## Clarifications (self-answered, loop policy — owner may revisit)
- Q: Deleting a label or category in use cascades and wipes categories, permissions and role grants. → **Decision 1:** refused with 422 `{"status":"fail","data":null,"message":<something went wrong>}` while categories (label) or permissions (category) use it; unused rows delete normally. Same policy as FE-3/FE-4. Handoff FE-9.
- Q: The new schema orders labels and categories for the side bar; Laravel had no order. → **Decision 2:** a new label/category goes last (`max(ordering)+1`); updates keep its place.

## Requirements
- FR-001: The 12 routes match Laravel's statuses, envelopes, resources and raw-key messages.
- FR-002: Update writes `key`/`icon` only when sent (a sent null clears).
- FR-003: Decisions 1–2.

## Success criteria
- SC-001: S-032 goldens (recorded from Laravel) and every earlier replay pass.
- SC-002: The coverage gate is at 100%.
- SC-003: Red demos prove the in-use refusal and the partial update.
