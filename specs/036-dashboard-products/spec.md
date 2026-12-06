# Feature Specification: Dashboard products and dashboard provider (S-036)
**Branch**: `p20-dashboard-products` · **Created**: 2026-12-06 · **Input**: route manifest S-036 (14 routes), Laravel `Dashboard/ProductController`, `ProductRequest`, `UpdateQuantityRequest`, `Dashboard/ProviderController` (show/store/update/products), `ProviderRequest`, `ProductResource`, `SimpleProductResource`, `ProviderResource`.

## Context & ground-check (Laravel origin/release)
- Product routes (`auth:api`, dashboard):
  - `index`:
    - Filters: `keyword` (name OR desc LIKE, **ungrouped**), `provider_id`, `code`, `verification_status`, `needs_verification`, `category_id` (the active leaves under its root).
    - Sorting: `?sort=<any column>&order=` — an **unvalidated** `orderBy`, so an unknown column is a 500.
    - Paginated by 16 with `SimpleProductResource`.
  - `products_without_paginate`: filters `name` and `code`; ordered by id.
  - `category/{id}/products`: products in the category's last-level leaves, newest first. `lastLevel(Category::find(missing))` → 500.
  - `show`, `store`, `update`:
    - `ProductRequest` refusals run before validation (shared with S-035's `OwnProductRequest`).
    - `store` answers 200 `success_add`, `update` answers `success_update`.
    - Details are `updateOrCreate`d by `product_detail_id`, but the product_details table has no such column, so **every update with an existing detail answers 422**.
    - Media `image_id` is looked up unscoped.
  - `destroy` soft-deletes the product and deletes its media files; listings stay.
  - `products/images/{id}` deletes any product image.
  - `products/{id}/details/{detail}`:
    - DELETE removes a variant and its images.
    - PATCH adds stock (`UpdateQuantityRequest`) and answers with the literal key `dashboard.update.success`.
- Provider routes:
  - `provider/{id}` show prints `ProviderResource`:
    - user, `store_data`, `products`, `categories`.
    - `categories` is the `category_provider` of `?provider_id`, otherwise of the **auth user** (the admin).
  - `provider` store:
    - Runs `ProviderRequest` and creates the user, provider, wallet and category links.
    - The store phone is the user phone.
    - The catch `dd($e)` → 500.
  - `provider/{id}` update:
    - Missing provider → 500.
    - An unsent `country_id` nulls the phone code and country.
  - `provider_products/{id}`: the provider's listed products. With `keyword`, `whereTranslationLike` is given its arguments in the wrong order, so it always returns nothing.
- **.NET (exists vs missing)**:
  - Exists:
    - The S-033 dashboard people routes and printers.
    - The S-034/S-035 product loaders and printers.
    - `OwnProductRequest` refusals.
    - `LinkCategoriesAsync` (provider auth).
    - `CategorySizes`, features, uploads.
  - Missing: the 14 routes, and the `products.ordering` column (the Vue admin reads and writes `ordering`).
- **Scope: hybrid**. One migration (`ProductOrdering`: `ALTER TABLE products ADD ordering int NULL`). Refusals, people views and category linking are extracted into shared helpers.

## Clarifications (self-answered, loop policy — owner may revisit)
- **Decision 1:** the index `keyword` filter is grouped, so it cannot widen the other filters (S-030 decision 3 pattern).
- **Decision 2:** `sort` is whitelisted to `id`, `created_at`, `code`, `ordering`, `is_active` and `verification_status`; anything else sorts by id. `order=asc` (any case) ascends; any other value descends. Laravel passed the raw column to `orderBy`, which is an injection surface and a 500 for unknown columns.
- **Decision 3:** a leaf `category_id` filters by itself, where Laravel returned an empty list. `category/{missing}/products` answers an empty list where Laravel answered 500.
- **Decision 4:** a variant `features` entry that is not an object (the seed's `[1]`) prints `{feature:null, value:null, values:[]}`. Laravel answered 500 for every product carrying one.
- **Decision 5:** an update detail naming `product_detail_id` updates that variant, where Laravel answered 422 on every such update. New detail media are stored with option `product_detail`. A media `image_id` must belong to the product, otherwise 404.
- **Decision 6:** the store answer prints the in-memory model, as Laravel does: `verification_status` null, `is_active` false unless sent, `ordering` 0. The row is stored `pending`.
- **Decision 7:** for a provider store, the store phone is `provider_phone`; Laravel copied the user phone. Avatar and store image uploads are kept (S-033 decision 3).
- **Decision 8:** a provider update without `country_id` keeps the phone code and country, where Laravel nulled them. A missing provider (or one without a store) answers 404, where Laravel answered 500.
- **Decision 9:** the `provider_products` keyword filters by name/desc. Laravel's keyword search always returned nothing.
- **Decision 10:** an update that sends `product_details` without `category_ids` is served. Laravel's request looped over the missing `category_ids`, a 500 (found while recording S-037).
- Kept from Laravel:
  - `store_data.categories` are the auth user's provider categories, so an admin sees `[]`.
  - The top-level `categories` follow `?provider_id`, otherwise the auth user.
  - Deleting a product leaves its listings.
  - The quantity message prints its key.
  - `root(null)` (a sent category without a root) answers 500, as recorded.

## Requirements
- FR-001: The 14 routes match Laravel's statuses, envelopes, resources, refusals and messages.
- FR-002: Decisions 1–9.
- FR-003: The `products.ordering` column, nullable, read and written by the dashboard.

## Success criteria
- SC-001: The S-036 goldens (recorded from Laravel, 2 scenarios) and every earlier replay pass.
- SC-002: The coverage gate is at 100%; the new classes are covered by the S036 integration tests.
- SC-003: The red demos prove decisions 3, 5, 7, 8 and 9.
