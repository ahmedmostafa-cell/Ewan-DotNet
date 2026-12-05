# Deep Review: S-024 Features

> **SELF-REVIEW** (loop approach A).

## A. Verdict
**PASS**. All findings were fixed on the branch.

## B. Findings
Issue 1: [HIGH] Missing columns `features.is_active` / `features.ordering`. Additive migration `FeatureFields`. The
generated backfill used the CLR default `false`, which would have switched every existing feature off. It was corrected to
`defaultValue: true` and the generated SQL was read. Ordering defaults to 0 (Laravel's NULL, same rule as colors/sizes).
Issue 2: [HIGH] The evaluator skipped missing wildcard tails, so `values.*.en.value` → `required` was never reported for an
item without `en`. `LaravelValidationData.Expand` now fills the tail under array items like Laravel's
`initializeAttributeOnData` → `data_set($data, $pattern, null, false)`. I traced this against Laravel 8 `data_set` fill mode:
an empty or partial map item gets filled; a string item and a string intermediate do not, because the non-array branch only
writes the leaf when overwriting. Unit-tested, and all earlier goldens still replay (red demo F3).
Issue 3: [MEDIUM] Update without `values`: Laravel's `foreach (null)` throws inside the try, so it rolls back and returns the
422 fail body. Reproduced for parity (recorded golden; red demo F2 proves nothing is saved).
Issue 4: [MEDIUM] `POST feature/{id}/values` without a list: Laravel 500 (`createMany(null)`, uncaught). Now returns the
existing 422 fail body as a reviewed bug fix; documented in FE-7 (the dashboard always sends `values`, so it needs no change).
Issue 5: [MEDIUM] Delete-value must be scoped to its feature (`where('feature_id')->findOrFail`). A value of another feature
gets 404 (red demo F4).
Issue 6: [LOW] The index keyword uses `LIKE` with no wildcards (whole-name match, any locale). Kept for parity (red demo F1).
Issue 7: [LOW] `value_id` of another feature creates a new value (Laravel's `updateOrCreate` is scoped to the relation).
Kept, tested.

## C. Checked, no issue
- Store answers 200 (`response()->json`, not a resource), unlike S-023's 201 resources. Matches the recorded golden.
- Category links: store attaches, and update syncs only when `category_ids` is non-empty. Destroy removes links, values and
  the feature in one transaction.
- Dashboard group is mapped with `MapDashboard().RequireLaravelAuth()`, and permission refusals are tested.

## IMPLEMENTATION FIX TASK
Story: S-024
Fix the following issues: (none — all findings fixed on the branch)
