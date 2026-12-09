# Deep Review: S-021 Dashboard Sliders

> **SELF-REVIEW** (loop approach A). Design follows S-019 (content pages) and S-036 (dashboard products).

## A. Verdict
**PASS** — findings fixed on the branch.

## B. Findings
Issue 1: [HIGH] `slider_translations.slug` was missing (index searches it, `SimpleSliderResource` prints it) — additive
migration `SliderSlugs` (one nullable `varchar(255)`; SQL read).
Issue 2: [HIGH] V2 with no `product_ids` (provider slider) crashed Laravel (`whereIn(null)` TypeError → 500); the check
now runs only when ids are sent (decision D2, branch row, test).
Issue 3: [MEDIUM] V2 update's `{id}` parameter hides the slider from `SliderRequest`: store rules apply and its own
ordering counts as taken — kept (golden step 11; test).
Issue 4: [MEDIUM] Multipart bodies on a real `PUT` are not parsed (PHP; compat rule 12) — form updates use `POST` +
`_method=PUT`, as the Vue admin does; tests follow that.
Issue 5: [MEDIUM] `product_ids` is printed back as sent (strings from forms, numbers from JSON, objects stay objects);
stored with its JSON types and printed through `PhpJson`. Ids resolve as MySQL casts them (`"4x"` → 4, 1.5 → none).
Issue 6: [MEDIUM] `category_id` has no `nullable`, so a present null fails `exists` (422) — reproduced; `provider_id`
and `product_ids` are nullable for the other type and clear.
Issue 7: [LOW] Store answers the in-memory model: `is_active` only as sent (absent → `false`) though the row defaults
to active (show → `true`) — reproduced.
Issue 8: [LOW] Laravel's `try` masks every write failure as 422; only the case MySQL refuses (non-integer
`ordering`, no type rule) answers the 422 (`messages` from the dashboard file, Arabic in both languages); others stay 500.
Issue 9: [LOW] The client home slider image URL and the dashboard's now share one helper (`SliderEndpoints.Image`).

## C. Coverage validation
✓ spec FR-001…FR-005 · ✓ tasks T001–T007 · Application slider classes 100% line/branch.

## IMPLEMENTATION FIX TASK
Story: S-021
Fix the following issues: (none — all findings fixed on the branch)
