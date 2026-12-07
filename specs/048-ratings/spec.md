# Feature Specification: S-048 — ratings (client, provider, dashboard)

**Story:** S-048 · **Branch:** `p32-ratings` (stacked on S-047) · **Scope:** hybrid (new endpoints over existing tables; migration `RatingRateDecimal`)

## Ground check (exists vs missing)
- Exists: `ratings` / `rating_images` (`Rating`, `RatingImage`), `rate_titles` (S-025), `ProviderListingVariant.RateAvg`, the product-details review printer (S-039, `ReviewImages`), client `SimpleOrderResource` data (S-044), provider `SimpleProductResource` on a listing (S-034), client `SimpleProviderResource`, `SimpleUser`, permissions `rates.index|show|destroy`, simulation-seeded ratings.
- Missing: the 8 routes; `rate` stored as an integer (Laravel's is a double: 4.5 is valid).

Laravel (origin/release): `Api/Client/Rate/RateController@index|store|show|myRates` + `ProviderProductRateRequest` + `ProviderProductRateObserver` (images), `Api/Provider/Rate/RateController@index`, `Api/Dashboard/Rate/RateController@index|show|destroy`; resources client `ProviderProductRateResource`, `MyRateResource`, dashboard `ProviderProductRateResource`. Frontends (`feature/ui-unified-shell`): Ewan-Vue-Admin `views/company/rates/index.vue` (list with `from_date`/`to_date`/`page`, delete). The provider panel has no ratings screen; the mobile apps call the client and provider routes.

## Clarifications (self-answered, loop policy — owner may revisit)
- **Decision 1 (security, class 1):** Laravel let any client rate any order and any variant (`exists:orders,id`, `exists:provider_product_details,id`), so anyone could rate any product, as anyone's order. Here `order_id` must be one of the token user's orders and `provider_product_detail_id` a line of that order (422 with Laravel's `exists` message on the field otherwise). Any order status is accepted, as Laravel (the app offers rating after delivery).
- **Decision 2 (integrity):** Laravel added a new row on every submit, so one buyer could push a product's average without limit. Here one rating per (order, variant, user): a repeat **replaces** the rating (rate, title, emoji, review; new images replace the old ones) and answers it with the same id. Ratings of the same variant from different orders stay separate.
- **Decision 3 (reproduced):** shapes and messages as Laravel: `rate` printed truncated to an integer, `emoji` printed as a string (Laravel's column is a string), `images` keyed from 1 or `[]`, `created_at` `Y-m-d` (none on the dashboard resource), the title in the request's locale (null when it has no text in it), a deleted rater or store prints `null`; the variant list adds `num_of_reviews`, `avg_rate` and the five star shares as PHP divisions (an exact share is an integer, any other a float; all 0 without ratings), newest first; own lists unpaginated; the dashboard paginated (15), filtered on the rating day only when `from_date` is given (`to_date` defaulting to today, Riyadh days as S-044); show/delete 404 on a missing or non-numeric id; delete answers `deleted_successfully`.
- **Decision 4 (data):** migration `RatingRateDecimal` makes `ratings.rate` `decimal(3,2)` so half stars survive (values 1–5). The variant's `rate_avg` is recomputed on store **and on dashboard delete** (Laravel left the deleted rating in the average), and is 0 when none is left.
- **Decision 5 (reproduced):** the provider list is every rating of the store's orders (`provider_id`), newest first; another store's token sees none.

## Requirements
- FR-1 the 8 routes with Laravel's URIs, permissions, shapes and messages.
- FR-2 migration `RatingRateDecimal` (`ratings.rate` int → decimal(3,2), lossless).
- FR-3 golden from Laravel replays; integration tests cover every branch; 100% line + branch.
