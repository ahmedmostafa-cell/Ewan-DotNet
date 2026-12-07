# Feature Specification: S-041 — client cart

**Story:** S-041 · **Branch:** `p25-carts` (stacked on S-040) · **Scope:** extend-only (no model change, no migration)

## Ground check (exists vs missing)
- Exists: `carts` / `cart_items` (no `provider_id`: S-026 derives the provider from the lines; lines cascade with their cart), `coupons`, `addresses`, `cities` (`is_shipping`, `shipping_price`), `orders` / `order_items`, `ISettings`, `ClientCatalogLoader` (S-039) for listing variants with `is_fav`; S-026 merges the guest cart at verify; S-034 deletes lines with their variants.
- Missing: the 6 routes; `IAppDb.Coupons`; the validator's `required_if`.

Laravel (origin/release `Api/Client/Cart/CartController`, `CartRequest`, `UpdateProductCountRequest`, `App\Traits\Cart`, `CartResource` / `CartItemResource` / `SimpleProductDetailResource` / `SimpleStoreResource`): public routes (no auth middleware); the cart of the token user (no guest token), else of the `guest_token`. `cartResponse` prints the cart with `coupon_price`, `currency`, `vat_percentage`, `vat_price`, `shipping_price` (= round(shipping) × providers × 75%), `total_product`, `total_price` (lines − coupon + raw shipping + VAT), `count_of_cart`. Stock checks run in `rules()` before validation (422 `needed_quantity_does_not_available`); `update_count` 404s for a line outside the caller's carts; `reorder` catches every exception as 500 `something_went_wrong_please_try_again`.

## Clarifications (self-answered, loop policy — owner may revisit)
- **Decision 1:** a missing or emptied cart answers 200 with the empty-cart envelope (`data: null`, `cart is empty`, zeros) — the branch Laravel wrote. Laravel read `$cart->id` before its null check, so GET without a cart, deleting the last line and clearing the cart all answered **500** (recorded).
- **Decision 2 (security):** `DELETE carts/{item_id}` deletes only a line of the caller's cart (else 404). Laravel deleted **any** cart's line by id.
- **Decision 3:** the cart's store is the first line's provider, and shipping counts the distinct providers of the lines. Laravel stored a provider per line, but guest lines all took the cart's first provider and reordered lines none (shipping 0).
- **Decision 4:** kept from Laravel: `total_price` adds the raw shipping while `shipping_price` shows 75% × providers; the coupon preview applies any existing code (no active/date/usage checks — left to checkout, S-04x); VAT on the lines before the coupon; a store without coordinates is measured from 0,0; `reorder` failures answer the caught 500; the routes stay public.
- **Decision 5:** a non-numeric or boolean `quantity` / `count` is answered by validation (422 "must be a number"). Laravel compared it as a string (422 needed quantity) or hit a TypeError (500).
- **Decision 6:** the distance's cosine is clamped to [−1, 1] (Laravel's `acos(1 + ε)` gave NaN, a 500).
- **Decision 7:** `reorder` replaces all of the user's carts and merges repeated variants into one line (one line per variant).
- **Decision 8:** a decimal quantity is stored rounded, as MySQL stored Laravel's.

## Requirements
- FR-001: the 6 routes match Laravel's statuses, envelopes, resources and messages (golden).
- FR-002: decisions 1–8.
