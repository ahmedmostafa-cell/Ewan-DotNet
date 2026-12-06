# Feature Specification: Dashboard products V2 (S-037)
**Branch**: `p21-dashboard-products-v2` · **Created**: 2026-12-06 · **Input**: route manifest S-037 (10 routes), Laravel `V2/Dashboard/Product/ProductController`, `V2/Dashboard/Product/ProductRequest`, `ProductVerificationService::applyChildChangesToParent`, `routes/api/v2/dashboard.php`.

## Context & ground-check (Laravel origin/release)
- Routes are `/api/v2/dashboard/...` under **`auth:api` only**, with no permission middleware.
- The resources are V1's (`Dashboard/Product/ProductResource`, `SimpleProductResource`).
- Differences from V1 (S-036):
  - `index`: the keyword also matches `code` exactly (still ungrouped).
  - `store`:
    - The product is stored `verified`.
    - A `ProviderProduct` (listing) for `provider_id` is created, with a `ProviderProductDetail` per detail (quantity, limit, price, `price_after`, `is_offer`, percentage).
  - `update`:
    - A **revision** (`parent_id` set) goes through `updateAndApplyChildProduct`: it is updated like a product, set `verified`, and merged into its original by `applyChildChangesToParent`. The answer is the original (or the revision when the merge returns false).
    - A **verified product with live revisions** answers 422 `cannot_edit_verified_product_with_children`.
    - Anything else is updated as in V1, with the listing `firstOrCreate`d and its variants `updateOrCreate`d from the detail (falling back to the variant's values).
  - `ProductRequest`:
    - `findOrFail` runs first.
    - `code` uniqueness ignores the product's family (itself, its revisions, its original and the original's revisions, trashed included).
    - `limit_num`, `quantity`, `price` and `offer_price` are `nullable|numeric|gt:0`.
  - `destroy`, image and variant deletes, `updateQuantity`, `products_without_paginate`, `category/{id}/products`: as in V1.
- The merge (`applyChildChangesToParent`):
  - Copies the product columns, translations, the **first** variant and the **first** listing variant (`product_detail_id` included), and syncs categories.
  - For each revision image: deletes the original's images of that option, then creates a row with the revision's file name, though the file stays in the revision's folder.
  - Soft-deletes the revision.
- **.NET (exists vs missing)**:
  - Exists:
    - S-036's handlers and printers.
    - S-035 revisions: `RevisionOfProductId`, copies of the first variant, listing variant and images.
    - `IPublicDisk.Read`.
  - Missing: the 10 routes, the merge, the V2 rules, and V2 catalog entries.
- **Scope: extend-only** (no model change, no migration).

## Clarifications (self-answered, loop policy — owner may revisit)
- **Decision 1:** the keyword (name, desc or code) is grouped, as in S-036 decision 1.
- **Decision 2:** S-036 decisions 2–6 apply to V2:
  - sort whitelist;
  - leaf categories;
  - plain feature ids;
  - updates by `product_detail_id`, with `image_id` scoped to the product;
  - the in-memory store answer, which prints `verification_status: verified`.
- **Decision 3:** an update that sends `product_details` without `category_ids` is served. Laravel's request looped over the missing `category_ids`, a 500 (V1 too).
- **Decision 4:** the store answer prints the in-memory model, as in S-036 decision 6.
- **Decision 5:** `code` uniqueness ignores the product's family (Laravel), so a revision may keep its original's code.
- **Decision 6:** listing variants are priced from the saved variant:
  - quantity, limit and price;
  - `price_after` = offer price;
  - `is_offer` when an offer is set;
  - percentage = (price − offer) / price × 100.
  These values equal Laravel's sent-value-or-variant fallbacks.
- **Decision 7:** a verified product with a live revision cannot be edited (Laravel, 422 `messages`).
- **Decision 8:** the merge fixes Laravel's defects.
  - **Images:** the revision's files are **copied into the original's folder** (Laravel pointed rows at files left in the revision's folder). Each option the revision has replaces the original's images of that option with **all** of the revision's (Laravel kept only the last).
  - **Variant images:** the revision's first-variant images replace the original's first-variant images.
  - **Listing:** the original's listing variant keeps selling the original's variant (Laravel copied `product_detail_id`, pointing it at the revision's variant). The revision's listings are deactivated.
- **Decision 9:** the V2 routes need the V1 permissions (`products.index`/`store`/`show`/`update`/`destroy`). Laravel asked only for a token, so any provider or client could edit any product. The catalog generator gates `/api/v2/dashboard/` routes with their V1 keys: verification (S-038) uses `products.*`, slider uses `slider.*`.
- Kept from Laravel:
  - Only the first variant and listing variant merge.
  - The original's verification fields are overwritten by the revision's (`verification_date`, comment).
  - The answer after a merge is the original.

## Requirements
- FR-001: The 10 routes match Laravel's statuses, envelopes, resources, refusals and messages.
- FR-002: Decisions 1–9. `RevisionMerge` is public, for S-038's verify route.

## Success criteria
- SC-001: The S-037 golden (recorded from Laravel, including the merge) and every earlier replay pass.
- SC-002: The coverage gate is at 100%; `RevisionMerge` reaches 100% from the S037 tests alone.
- SC-003: The red demos prove decisions 1, 5, 6, 7, 8 and 9.
