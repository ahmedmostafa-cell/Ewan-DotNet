# Feature Specification: Rate titles & reject reasons (S-025)
**Branch**: `p09-rate-titles-reject-reasons` · **Created**: 2026-12-05 · **Input**: route manifest S-025 (11 routes).

## Context & ground-check (Laravel origin/release; .NET after S-024)
**Rate titles** — `Api/Dashboard/RateTitle/RateTitleController` (`rate_titles.*`): index `latest()->paginate()` (no
keyword); store `RateTitle::create(validated)` → `RateTitleResource::make` → **201** (`wasRecentlyCreated`); show; update
(`findOrFail` **inside** the try, so a missing id → 422 fail body, not 404) → 200; destroy (hard delete; legacy FK
`provider_product_rates.rate_title_id` ON DELETE SET NULL; translations cascade). Any exception in store/update → 422
`{"status":"fail","data":null,"messages":…}`. RateTitleRequest: `{locale}.title` `required|string|between:2,45`.
RateTitleResource: `id`, `created_at` (`Y-m-d`), then `{locale}: {title}` (null when null).

**Reject reasons** — `Api/Dashboard/RejectReason/RejectReasonController` (`reject_reason.*`): index (`when(keyword)`
truthy → `whereTranslationLike('name', "%kw%")`, any locale; `orderBy id desc`, paginate 15); `all_reject_reason`
(`RejectReason::get()`, id order, collection); store → `response()->json([...])` **200**; show; update (`refresh()`) →
200; destroy → `{"data":null,"status":"success","message":…}` (data first, singular `message`). No try/catch. Model has no
SoftDeletes trait (hard delete; legacy FK `orders.reject_reason_id` ON DELETE SET NULL). RejectReasonRequest: `type`
`nullable|in:client,provider`; `category_id` `nullable|exists:categories,id`; `{locale}.name` `required` (store) /
`nullable` (update) `|string|between:2,250`; `{locale}.desc` `nullable|string|between:2,10000`.
RejectReasonResource: `id`, `name` (`(string)` current locale, no fallback → ""), `type` (null when null), `category`
(SimpleCategoryResource; **null** when the category is missing/deleted: nested null resource → null), `desc` (current
locale), `created_at` (`Y-m-d`), then `{locale}: {name, desc}`.

**.NET gaps** (`Domain/Model`): `RejectReason.Type` non-null, no `CategoryId`; `RejectReasonTranslation` has no `Desc` →
migration `RejectReasonFields` (type nullable, `category_id` nullable FK → categories, translation `desc` text). Delete
of a referenced rate title / reject reason would hit FK RESTRICT → reproduce Laravel's SET NULL explicitly.
Categories are soft-deleted in .NET (S-022); Laravel hard-deleted them, so a deleted category fails `exists` and prints
`category: null` — the filtered `Categories` set and `CategoryCatalog` give the same result. **Scope: hybrid.**

## Clarifications (self-answered, loop policy)
- Q: Rate-title update of a missing id → Laravel 422 fail body (findOrFail inside try). Reproduce? → **Yes** (parity).
- Q: Reject-reason update with `{locale}.name` null/"" (nullable on update, `ConvertEmptyStringsToNull`) → Laravel writes
  NULL into a NOT NULL column → uncaught 500. → **422 fail body**, nothing saved (reviewed bug fix, FE-8; same policy as FE-7).
- Q: Deleting a rate title used by ratings / a reject reason used by orders → **Same as Laravel**: references set to
  null in the delete's transaction (orders keep their stored reason text).
- Q: Seeder → leave as is (types set; desc/category null like the Laravel recorder seed).

## Requirements
- FR-001 Migration `RejectReasonFields` (generated SQL read; existing types kept).
- FR-002 11 routes with Laravel's resources, statuses (rate-title store 201, reject-reason store 200) and message keys.
- FR-003 Reject-reason index: truthy keyword, `%kw%` LIKE on any locale's name, id desc, 15 per page; all = id order.
- FR-004 Partial updates: reject reason changes only sent fields/locales; `type`/`category_id`/`desc` may be cleared with null.
- FR-005 Deletes set referencing `ratings.rate_title_id` / `orders.reject_reason_id` to null in one transaction.
- FR-006 Goldens from Laravel (seed-agnostic via captures), behaviour tests, permission refusals, traceability rows.

## Success criteria
- SC-001 All S-025 goldens and every earlier replay pass. SC-002 Coverage gate 100%. SC-003 Red demos prove the
  201/200 split, the update-missing 422, the keyword wildcards and the delete SET NULL.
