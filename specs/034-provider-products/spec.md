# Feature Specification: Provider products (S-034)
**Branch**: `p18-provider-products` · **Created**: 2026-12-06 · **Input**: route manifest S-034 (18 routes → 14 after decision 5), analysis `03-api-provider.md` (Products, Help, Category, Filter).

## Context & ground-check (Laravel origin/release)
- `Provider/Product/ProductController`:
  - `index`: products the provider lists (`category_id` narrows), `latest()->paginate(20)`, ProviderProductDetailResource on **products**: the first catalogue variant's numbers and the first listing variant's `is_offer` (any provider).
  - `show`: `ProviderProduct::findOrFail` (not scoped to the provider).
  - `store` / `update` (ProductRequest: required on store, nullable on update; `product_detail_id` exists **for the sent product_id**):
    - `updateOrCreate` on the listing and on each priced variant.
    - A NOT NULL column written with null (missing `is_active` on store; null quantity / `is_offer` / price) or an undefined index (offer without `percentage`) is caught: 422 `fail`.
  - `destroy`, `deleteProductDetail` (the last variant deletes the listing): then the provider's listings in `category_id` or in the first category holding one (SimpleProductResource, paginated).
  - `deleteProductDetailsImage`: any image of any product (`messages` key).
- `Provider/Help/ProductController`:
  - `index` (catalogue, public): leaf categories of the category (`category_id` overrides). For roots with colour **and** size, Laravel joins on `': products.id'` → **always 500** (probe-recorded).
  - `search`: `(is_active AND in main-category leaves AND name LIKE) OR desc LIKE`; records names of 3–179 characters once.
  - `getSearchHistory` (own + top 5 popular), `deleteSearchHistory`.
- `Provider/Category/CategoryController`: `index` (categories of listed products), `categoryTree` (= dashboard tree).
- `Provider/Filter/FilterController@getCategoryFeatures` (public): sizes and colours (both gated on the root's `have_size`), the chain's features, the provider sort keys.
- **.NET (exists vs missing)**:
  - Exists: products/variants/images/translations, provider_listings (+ variants), searches, the category catalogue and tree printer, colour/size/feature lookups.
  - Missing: provider listing `is_active`/`ordering` (**migration**), every route and the product resources.
- **Scope: hybrid** (one migration; new feature folder `Products`).

## Clarifications (self-answered, loop policy — owner may revisit)
- Q: A priced variant without `product_detail_id`. → **Decision 1:** refused with Laravel's 422 `fail`. Every listing variant sells a product variant (R-01).
- Q: The colour+size catalogue 500. → **Decision 2:** implement the intent: filter by `color_ids`, `size_ids` and feature value ids; newest variant first; `new_arrival` by variant date; `recommended` shuffles. No golden step (Laravel has no 200 to record); proved by integration and red R3. FE-10.
- Q: Deleting a listing or variant that has orders or ratings. → **Decision 3:** refused with 422 `fail` (history is never cascade-deleted, R-01 §2). Otherwise its cart lines and favourites go with it (Laravel's cascades). FE-10.
- Q: Any provider may delete any product image. → **Decision 4:** only images of the provider's own products; else 404. FE-10.
- Q: The dashboard provider show/store/update/provider_products (moved here by S-033) are dashboard CRUD with their own request. → **Decision 5:** moved to S-036 (dashboard products), which prints the same product resources. Manifest S-034 14, S-036 14.
- Q: `provider_categories` holds roots and chosen sub-categories in one table (S-028 decision 4). → search's main category is the account's first **root** row (Laravel's table held roots only).

## Requirements
- FR-001: The 14 routes match Laravel's statuses, envelopes, resources (including the polymorphic ProviderProductDetailResource quirks) and messages.
- FR-002: Decisions 1–4; the migration keeps existing listings active.

## Success criteria
- SC-001: S-034 goldens (recorded from Laravel) and every earlier replay pass.
- SC-002: The coverage gate is at 100%; the new classes are 100% from the integration module alone.
- SC-003: Red demos R1–R5.
