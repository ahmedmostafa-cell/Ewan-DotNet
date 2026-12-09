# Feature Specification: Dashboard Sliders — v1 CRUD + V2 store/update (S-021)
**Branch**: `p40-sliders` · **Created**: 2026-12-09 · **Input**: route manifest S-021 (7 routes); S-016…S-019 patterns.

## Context & ground-check (Laravel origin/release; .NET at origin/main cf58efa)
Laravel `Api/Dashboard/Slider/SliderController` (apiResource `slider`) and `Api/V2/Dashboard/Slider/SliderController`
(store, update `{id}`), both on `SliderRequest`:
- `index`: `keyword` → `whereTranslationLike` over name/slug/desc, `orderBy('id','desc')->paginate(15)` →
  `SimpleSliderResource` (+ `status`, `message: ""`).
- `store`: `Slider::create(safe()->except('image'))` inside `try` (any exception → 422 `{status:fail,data:null,messages}`)
  → `SliderResource`, 201, `success_add`. `update`: `findOrFail` outside the `try` (404), provider type nulls
  `product_ids`, otherwise nulls `provider_id`; `fresh()` → `success_update`. `destroy`: `{status,data:null,messages}`.
- V2 adds, inside the `try`: `Product::whereIn('id', product_ids)->where('verification_status','!=','verified')->exists()`
  → 422 `product_not_verified`.
- `SliderRequest`: `$status = isset($this->slider) ? nullable : required` — `ordering` `$status|unique` (ignoring the
  routed slider), `is_active` `nullable|in:0,1`, `category_id` `required_if:type,category|exists`, `product_ids`
  required for category, `provider_id` required for provider `|exists:users,id`, `type` `required|in:provider,category`,
  per locale `name` `$status|string`, `desc`/`slug` `nullable|string`, `image` `$status|file`.
- `SliderResource`: id, ordering, is_active, `images` `{locale:url}` (`[]` none), `image`, `product_ids` (json cast, as
  sent), `products` (`SimpleProductResource` of `whereIn`), `category_id` (`SimpleCategoryResource`), type, `provider`
  (`SimpleProviderResource`), created_at, then each locale `{name, desc}`. Observer stores `{locale}[image]` under
  `images/sliders/`, replacing the old file; delete removes the files. No SoftDeletes trait → hard delete.

| Item | .NET before S-021 |
|---|---|
| `Slider`/`SliderTranslation` entity, FKs, seed (3 sliders) | exists (R-01/R-02) |
| translation `slug` | **missing** → migration `SliderSlugs` |
| client home slider image URL | exists (`ClientCatalogEndpoints`) → shared `SliderEndpoints.Image` |
| `slider.*` permission keys | exist |
| dashboard features/endpoints, products-by-ids query | **missing** |

**Scope: hybrid.**

## User scenarios
- **US1 (P1)** The admin lists/searches, shows, adds, edits and deletes sliders (category with products, or provider)
  with per-language images, exactly as today.
- **US2 (P1)** V2 store/update refuse products that are not verified.
- **US3 (P1)** All 7 routes require the `slider.*` permission.

## Requirements
- FR-001 Migration `SliderSlugs`: `slider_translations.slug` (nullable).
- FR-002 Handlers for index/show/store/update/destroy (v1) and store/update (V2) with the rules, envelopes and
  resources above (golden-verified).
- FR-003 `product_ids` stored as PHP `json_encode` of the input and printed back unchanged; products resolved as
  MySQL compares the ids.
- FR-004 Images per locale: new file stored, row saved, old file deleted after commit; destroy deletes files after the
  delete; a failed delete is logged only.
- FR-005 Goldens recorded from Laravel; ids captured from list responses.

## Clarifications
### Session 2026-12-09 (loop policy: answered with recommendation)
- D1 V2 update's `{id}` hides the slider from `SliderRequest` → store rules (names, images, ordering required, own
  ordering counts as taken). → **Keep** (contract; golden step 11).
- D2 V2 with no `product_ids` (provider type): Laravel's `whereIn('id', null)` is a TypeError → 500. → **Skip the
  check** when no ids are sent (rev 4 bug fix; branch row `branch:S-021:v2-provider-without-products`).
- D3 `product_ids` keeps the sender's types (`["2"]` from a form, `[2]` from JSON); a scalar is one id. → keep.
- D4 Add `slug` (searched and printed); `link_name` is never exposed → not added.
- D5 Store answers 201 (Laravel's resource for a model created in the request). `is_active` in the store response is
  only what was sent (in-memory model; absent → `false`), the row defaults to active.
- D6 Laravel's `try` masks any write failure as 422 — reproduced only for the case MySQL refuses (non-integer
  `ordering`, which has no type rule); other failures stay 500 (as S-019).
- D7 Image upload paths cannot be expressed in golden scenarios → integration tests.

## Success criteria
SC-001 golden replays; SC-002 behaviour tests incl. images, V2 check, search, validation; SC-003 permission refusals;
SC-004 red demos; coverage gate; 0 warnings; format clean.
