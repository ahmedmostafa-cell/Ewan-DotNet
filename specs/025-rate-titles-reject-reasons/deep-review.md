# Deep Review: S-025 Rate titles & reject reasons

> **SELF-REVIEW** (loop approach A).

## A. Verdict
**PASS**. S-025's own findings are fixed on the branch. One pre-existing finding in merged stories (Issue 7) is logged as
a follow-up.

## B. Findings
Issue 1: [HIGH] Deleting an in-use rate title or reject reason. The .NET FKs (`ratings.rate_title_id`,
`orders.reject_reason_id`) restrict deletes, while Laravel's FKs are `ON DELETE SET NULL`, so a delete would fail with an FK
error (500). Fixed with an explicit SET NULL inside the delete transaction. Tested by exact row ids: orders keep their stored
reason text. Red demo R4 shows the FK error body without the fix.
Issue 2: [HIGH] Missing columns for reject reasons (`category_id`, translation `desc`) and a non-null `type`. Additive
migration `RejectReasonFields`; I read the generated SQL. Existing types are kept and the new columns are nullable. The
category FK is RESTRICT, which is safe because categories are only soft-deleted (S-022).
Issue 3: [MEDIUM] The two store statuses differ: a rate title is a resource of a model created in the request (201), while
a reject reason uses a hand-built `response()->json` (200). Both are pinned by goldens and tests (red demo R1).
Issue 4: [MEDIUM] A rate-title update of a missing id returns Laravel's 422 fail body (`findOrFail` inside the try), not
404 (red demo R2). The FormRequest validates before the lookup on both resources: missing id plus invalid body gives
validation errors, and missing id plus valid body gives 422 (rate title) or 404 (reject reason). All of this is recorded.
Issue 5: [MEDIUM] Reject-reason update with a null or "" name. In Laravel this writes NULL into a NOT NULL column and
returns 500. Here it returns the 422 fail body and saves nothing (FE-8; the dashboard form always sends both names).
Issue 6: [LOW] Rate-title `latest()` breaks `created_at` ties by id desc. Laravel's order for ties is undefined (the
recorder seed returned id asc), and only shape is compared.
Issue 7: [LOW, pre-existing — S-016…S-024] Those handlers look the row up **before** validating. Laravel resolves the
FormRequest first, so on an update of a missing id with an invalid body Laravel returns 422 validation errors where .NET
returns 404. No consumer edits a missing id, so this is a follow-up rather than a blocker. S-025 uses Laravel's order.

## C. Checked, no issue
- `exists:categories,id` against the soft-delete-filtered set matches Laravel, where categories were hard-deleted. A
  deleted category prints `category: null`, as Laravel's nested null resource does.
- Keyword: a truthy check, `%kw%` on any locale's name (red demo R3); `all_reject_reason` is in id order.
- All 11 routes are mapped through `MapDashboard().RequireLaravelAuth()` with Laravel's permission keys
  (`all_reject_reason` → `reject_reason.index`). Refusals are tested for no token, the accountant and a client.

## IMPLEMENTATION FIX TASK
Story: S-025
Fix the following issues: (none for S-025). Follow-up: Issue 7, validation order in the S-016…S-024 update handlers.
