# Feature Specification: Provider own products, V1 and V2 (S-035)
**Branch**: `p19-own-products` · **Created**: 2026-12-06 · **Input**: route manifest S-035 (10 routes), analysis `03-api-provider.md` (OwnProducts, R-SimpleProductV2), `ProductVerificationService`, `config/trackable_product_fields.php`.

## Context & ground-check (Laravel origin/release)
- `Provider/Product/OwnProductsController` and `V2/Provider/Product/OwnProductsController` (`apiResource own_products`, `auth:api`; V2 under `/api/v2/provider`):
  - `index`:
    - Filters: own products with `keyword` (code = OR name/desc LIKE, **ungrouped**), `code`, `category_ids` (existing ids; none → no filter).
    - V2 adds `verification_status` (accepted→verified, refused→rejected) and originals only unless pending/refused/rejected are asked for.
    - Sorting: `latest()->paginate(16)`. `most_popular`/`least_popular` join provider_products → order_items with an unqualified `provider_id` → **always 500** (recorded).
    - Resources: V1 `SimpleProductResource` (product branch); V2 adds verification state, revision links, `parent` (child only).
  - `show`: `Product::findOrFail` (any product), Help `ProductResource`.
  - `store` (`OwnProductRequest`):
    - Creates the product, an active listing, a product detail (V1 without `limit_num`), and a provider detail with `product_detail_id` null.
    - Categories are synced; `ProductObserver` uploads `images[]` and `size_guide`.
    - Answers 200 `success_add`. A caught exception answers 422 `fail` with a `messages` key.
  - `update`:
    - V1 updates any product in place. `offer_price` is written into `provider_product_details`, which has no such column, so every offer update fails: V1 `dd()` → 500, V2 → 422.
    - V2: a revision is edited in place; a pending revision blocks (422 `error`); a verified product's tracked changes create a pending child revision (`changed_fields`); anything else is edited in place (rejected → pending).
  - `destroy`: any product. It is soft-deleted, the observer deletes its images, the caller's listings of it are deleted, and V2 soft-deletes its revisions.
  - `OwnProductRequest::rules()` refusals run before validation:
    - The feature value must exist.
    - Pictures: a variant picture and a product picture cannot both be sent; a picture is required on store.
    - Colour and size must be allowed by each category's root.
    - All categories must share one root (`root_not_true`); `findOrFail` → 404; `root(null)` → 500.
- **.NET (exists vs missing)**:
  - Exists: products with revisions (`RevisionOfProductId`, `VerificationStatus`, `ReviewedAt`, `RejectedReason`), variants, images, listings, the S-034 loaders and printers, uploads.
  - Missing:
    - The 10 routes.
    - The validator's `gt`/`lt` rules.
    - `IPublicDisk.Read`, used to copy images into a revision.
- **Scope: extend-only** (no migration).

## Clarifications (self-answered, loop policy — owner may revisit)
- **Decision 1:** the keyword filter is grouped, so the list shows only the provider's own products. Laravel's ungrouped `orWhere` leaked other providers' products (S-030 decision 3 pattern).
- **Decision 2:** update and delete are limited to the caller's own products (404 otherwise). Laravel let any provider change or delete any product. `show` stays unscoped (Laravel).
- **Decision 3:** an update with `offer_price` applies the offer as intended: the variant's offer price, and the listing variant's `price_after`, `is_offer` and percentage of the price. Laravel failed on every such update.
- **Decision 4:** deleting soft-deletes the product and its revisions and deletes its product images and size guide. The provider's listings are deleted along with their cart lines and favourites. A listing whose variants were ordered or rated is history, so it is deactivated instead (R-01 §2).
- **Decision 5:** V1 follows V2's verification flow, because V1 let a provider change a verified product without review. V1 keeps its own envelope (`success_update`, data = the product or its revision). V1 answers 422 `fail` where it dumped the exception as a 500. V1 also stores `limit_num` on the variant.
- **Decision 6:** a sent `code` is applied, both in place and in a revision. V2 never wrote it, so approved code changes were lost.
- **Decision 7:** `most_popular` and `least_popular` are served: products ordered by the number of order lines on their listings, never-ordered products excluded, ties by newest. Laravel always answered 500 for these sorts (no golden step).
- Kept from Laravel:
  - A revision copies the original's verification date and comment.
  - Only the first variant and first listing variant are copied.
  - Images are copied unless new ones are sent. Uploads are stored once; Laravel stored them twice.
  - A listing variant sells the new variant (S-034 decision 1).

## Requirements
- FR-001: The 10 routes match Laravel's statuses, envelopes, resources, refusals and messages.
- FR-002: Decisions 1–7.

## Success criteria
- SC-001: The S-035 goldens (recorded from Laravel) and every earlier replay pass.
- SC-002: The coverage gate is at 100%; the new classes reach 100% from the integration module alone.
- SC-003: The red demos prove decisions 1–4 and the revision flow.
