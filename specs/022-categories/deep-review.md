# Deep Review: S-022 Categories

> **SELF-REVIEW** (loop approach A).

## A. Verdict
**PASS** — findings fixed on the branch.

## B. Findings
Issue 1: [HIGH] The R-02 seeder linked providers only to sub-categories — Laravel's model has one main category per
provider plus sub-categories, so "my categories" was empty for every provider and the shape golden accepted `[]` —
**fixed**: the seeder links each provider's main category; behaviour test asserts one main with two subs.
Issue 2: [HIGH] Laravel quirks reproduced from the recordings: the dashboard index keyword is
`(scope AND name LIKE) OR desc LIKE` (no grouping); `get_categories_features` uses only the first category (its own
`merge()` result is discarded); SimpleCategory `tag` is always null (not a translated attribute); `message` is `null`
on the dashboard index/main and client lists; `children` appears in the tree only when present.
Issue 3: [MEDIUM] CategoryRequest throws two custom 422 bodies from `rules()` before validating — reproduced in that
order (`verify the data`, `It is not possible to specify a color or size with a sub category`).
Issue 4: [MEDIUM] Provider routes without a token: `provider/categories` (Laravel: `null->providerCategory()` → 500) and
`provider/categories/{id}` now answer 401; `provider_clients` keeps Laravel's empty list.
Issue 5: [MEDIUM] Categories are soft-deleted (R-01) where Laravel hard-deleted and cascaded product links — the
category disappears from every list as before; products are not silently unlinked.
Issue 6: [LOW] Colors/sizes/features print `0`/`null`/`true` for `ordering`/`tag`/`desc`/`is_active` until S-023/S-024
add those columns (spec clarification 2).
Issue 7: [LOW] Evaluator gained `image` and `mimes` (content-sniffed type, `jpg` ≡ `jpeg`); migration `CategoryTag`.

## C. Coverage validation
✓ spec FR-001…FR-005 · ✓ tasks T001–T004

## IMPLEMENTATION FIX TASK
Story: S-022
Fix the following issues: (none — all findings fixed on the branch)
