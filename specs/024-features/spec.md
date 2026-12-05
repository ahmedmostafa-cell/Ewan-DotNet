# Feature Specification: Features (S-024)
**Branch**: `p08-features` · **Created**: 2026-12-05 · **Input**: route manifest S-024 (7 routes); S-022 (features in
`get_categories_features`).

## Context & ground-check (Laravel origin/release; .NET after S-023)
`Api/Dashboard/Feature/FeatureController` (`feature.*`): index (`whereTranslationLike('name', keyword)` — no wildcards,
any locale; `latest()->paginate()`; SimpleFeatureResource `id, name, is_active, ordering, categories`), store
(create + `values()->createMany` + `categories()->attach`, in a transaction), `POST feature/{id}/values`
(`addValueToFeature`, no validation), show, update (`updateOrCreate` per value by `value_id`, sync categories only when
`category_ids` is non-empty, response from `refresh()`), destroy (hard delete; legacy FKs cascade values and category
links), `DELETE feature/{f}/values/{v}` (value must belong to the feature). Store/update/add answer **200**
(`response()->json`, not a resource). Any exception inside the try → 422 `{"status":"fail","data":null,"messages":…}`.
FeatureRequest: `category_ids` `$status|array`, `category_ids.*` `nullable|exists:categories,id|distinct`,
`is_active` `$status|in:0,1`, `ordering` `nullable|unique:features,ordering,{id}`, `values` `$status|array|min:1`,
`{locale}.name` `$status|string|between:2,45|unique:feature_translations,name,{id},feature_id`,
`values.*.{locale}.value` `$status|string`. FeatureResource = Simple + `values` (`id, value, ar/en {value}`) + `ar/en {name}`.
.NET gaps: `features.is_active`, `features.ordering` (migration `FeatureFields`; existing rows backfilled **active**, not
the CLR default false). Evaluator: Laravel fills the missing tail of a wildcard (`values.*.en.value`) with null under array
items, so `required` reports it — the .NET expansion skipped missing paths. **Scope: hybrid.**

## Clarifications (self-answered, loop policy)
- Q: Update without `values` → Laravel's `foreach (null)` throws inside the try → 422 fail body. Reproduce? → **Yes** (parity; recorded).
- Q: `POST …/values` without `values` → Laravel 500 (`createMany(null)` TypeError, not caught). → **422 fail body** (reviewed bug fix, FE-7).
- Q: `value_id` of another feature → Laravel `updateOrCreate` scoped to the feature creates a new value. → **Same** (new value; id not forced).
- Q: ordering 0 → as colors/sizes: stored 0 = Laravel's NULL, never clashes.

## Requirements
- FR-001 Migration `FeatureFields` (is_active default true for existing rows, ordering default 0); seeder sets ordering.
- FR-002 7 routes with Laravel's resources, messages and statuses (200 on store).
- FR-003 Uniqueness: ordering within features; name across all feature translations except the edited feature's.
- FR-004 Values: store creates, update upserts by `value_id` (only sent locales change), add appends; delete value scoped to its feature.
- FR-005 Destroy removes values (translations cascade) and category links in one transaction.
- FR-006 Evaluator wildcard fill (unit-tested); all earlier goldens still pass.
- FR-007 Goldens from Laravel (seed-agnostic via captures); behaviour tests; permission refusals.
