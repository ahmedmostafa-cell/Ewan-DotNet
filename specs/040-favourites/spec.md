# Feature Specification: S-040 — client favourites (V1 and V2)

**Story:** S-040 · **Branch:** `p24-favourites` (stacked on S-039) · **Scope:** extend-only (no model change, no migration)

## Ground check (exists vs missing)
- Exists: `favourites` table and `Favourite` entity (S-026 merges guest favourites at verify; S-034 deletes them with variants); `ClientCatalogLoader` (S-039) prints listing variants with `is_fav`, rate, features, media; the matrix rows for the 4 routes (owner S-040, no evidence).
- Missing: the 4 routes and their handlers.

Laravel (origin/release): `Api/Client/Favourite/FavouriteController` and `Api/V2/Client/Favourite/FavouriteController`:
- `index`: the token user's favourites (`user_id`, `guest_token` null), else the `guest_token`'s (`user_id` null), else `[]`; V2 adds `whereHas('product', verified)`. Printed with `FavouriteProductDetailResource` (id, quantity, price, is_offer, percentage, price_after, currency, color, size, features, media, is_fav, rate, product: `FavProductResource` id, provider, name, media).
- `fav` (`FavRequest`: `provider_product_detail_id` required|exists, `guest_token` nullable|string; `getValidatorInstance()` **replaces the body id with the route's**): adds or removes the row of the user (else the guest token) and answers `{data: {is_fav}, status, message: edited_successfully}`. V2 first `findOrFail`s the variant and answers 422 `product_not_available` unless its product is verified.

## Clarifications (self-answered, loop policy — owner may revisit)
- **Decision 1:** the route id is the one validated and toggled; a body `provider_product_detail_id` is ignored (Laravel's `getValidatorInstance`). Proven by the golden (empty body toggles; body 999999 is ignored).
- **Decision 2:** a guest without `guest_token` may toggle — the row has neither user nor token and is never listed (Laravel). Kept: harmless, and the app always sends a token.
- **Decision 3:** a user's toggle ignores a sent `guest_token` and only touches the user's own rows (user_id set, guest_token null), matching the listing's filter.
- **Decision 4:** V2's `fav` on a variant whose product is gone (soft-deleted) answers 422 `product_not_available` (Laravel read `verification_status` of null).
- **Decision 5:** V1's list prints favourites of gone or unverified products with FavProductResource's empty values (null name, no media) — Laravel's behaviour, kept; V2 hides them.
- **Decision 6:** favourites are listed by variant id (Laravel's default order).

## Requirements
- FR-001: the 4 routes match Laravel's statuses, envelopes, resources and messages (golden).
- FR-002: decisions 1–6.
