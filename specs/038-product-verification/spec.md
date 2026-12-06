# Feature Specification: Product verification V2 (S-038)
**Branch**: `p22-product-verification` · **Created**: 2026-12-06 · **Input**: route manifest S-038 (4 routes), Laravel `V2/Dashboard/Product/ProductVerificationController`, `ProductVerificationService` (`getChangedFieldsBetweenProducts`, `applyChildChangesToParent`, the two notification senders), `Notifications/Product/ProductVerification{Approved,Rejected}Notification`.

## Context & ground-check (Laravel origin/release)
- `GET /api/v2/dashboard/verification/products/{id}`:
  - findOrFail; prints the **raw Eloquent arrays** of the product with `provider`, `parent` (details, categories, media), `children` (details, categories, translations), `categories` (pivot, translations), `productDetails`, `media` and `translations`.
  - Also prints `is_child` and `verification_status`.
  - For an original with a pending revision: `changes` (`getChangedFieldsBetweenProducts` over `trackable_product_fields`), `pending_child` (raw, with translations) and `has_pending_children`.
- `GET .../stats`: pending / new pending / updates pending / verified today / rejected today (`whereDate(verification_date, today())`, Asia/Riyadh); soft-deleted rows excluded.
- `POST .../products/{id}/verify`:
  - `notes` nullable|string|max:1000, validated before findOrFail.
  - Sets verified, `verified_by`, `verification_comment = notes`, `verification_date`.
  - A revision is merged into its original; if the original is gone, Laravel rolls back and answers 422 `fail` "Failed to verify product: Failed to apply child changes to parent product".
  - Answers `data: null` with English messages; then notifies the provider (database + FCM).
- `POST .../products/{id}/reject`: `rejection_reason` required|string|max:1000; sets rejected and the comment; notifies the provider.
- Middleware: `auth:api` only.
- **.NET (exists vs missing)**:
  - Exists:
    - `RevisionMerge` (S-037);
    - `INotificationWriter` and `IPushNotifier` (S-012; first feature use);
    - the V2 verification catalog entries (S-037 decision 9);
    - the revision model (S-035).
  - Missing: the 4 routes, the product-vs-product diff, and raw-array printing.
- **Scope: extend-only** (no model change, no migration).

## Clarifications (self-answered, loop policy — owner may revisit)
- **Decision 1:** the routes need `products.show`, `products.index` and `products.update` (S-037 decision 9). Laravel allowed any token, so a provider could approve their own products.
- **Decision 2:** the raw arrays keep Laravel's keys. Columns the new schema does not keep print Laravel's defaults or values that Laravel never changes:
  - product and variant `number_of_request_*` / `rate_avg_*` print 0 (never written in Laravel);
  - `added_by_id`, `color_data`, `size_data` and media `color_id` / `media_type` / `short_link` print null;
  - user `whatsapp`, `cover` and `referral_code` print null; `rate_avg` prints 0 (never written);
  - `is_admin_active_user` prints 0 for providers and 1 otherwise. Laravel's registration values; never enforced (analysis R-54).
- **Decision 3:** the provider's `reset_code` and `verified_code` print null. Laravel exposed the one-time codes.
- **Decision 4:** `changes` fixes:
  - Category changes print category names in the request locale. Laravel's `pluck('name')` on a translated column was an SQL error (500).
  - Product images are compared by file name and printed as URL lists. Laravel never reported images.
  - The size guide is compared by file name. Laravel compared URLs that contain the product id, so every size guide showed as changed.
  - `percentage` is dropped: never a product attribute, so never reported.
- **Decision 5:** an absent `notes` stores null (as Laravel).
- **Decision 6:** the push goes out in the provider's locale (any locale other than `ar` gets English; Laravel's title was null for other locales). The database row follows Laravel's `toDatabase()` key order.
- **Decision 7:** "today" is the Asia/Riyadh calendar day.
- Kept from Laravel:
  - the English-only messages;
  - the 422 when the original is gone (rolled back);
  - a merge gives the original the revision's provider;
  - notifications only when the product has a provider;
  - for a revision, the notification names the revision's id.

## Requirements
- FR-001: the 4 routes match Laravel's statuses, envelopes, raw keys, messages and FCM side effects.
- FR-002: decisions 1–7.

## Success criteria
- SC-001: the S-038 golden, recorded from Laravel (revision, rejection, second revision merged, original rejected then verified, stats, 404s and 422s), replays; every earlier replay still passes.
- SC-002: coverage gate at 100%; the S-038 handlers and endpoints reach 100% from the S038 tests alone.
- SC-003: red demos prove decisions 1, 3, 4 and 5 and the rollback.
