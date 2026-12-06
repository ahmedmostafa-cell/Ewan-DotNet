# Feature Specification: Client catalogue (S-039)
**Branch**: `p23-client-catalogue` · **Created**: 2026-12-07 · **Input**: route manifest S-039 (14 public client routes), Laravel `Api/Client/Home/HomeController`, `Product/ProductController`, `Filter/FilterController` and their resources (`SliderResource`, `SubCategoryResource`, `Client/Help/CategoryResource`, `ProviderCategoryResource`, `DetailedProviderResource`, `Client/Provider/ProviderResource`, `SimpleProductResource`, `Client/Product/ProductResource`, `ProviderProductDetailResource`, `ProductDetailResource`, `FeatureResource`, `CategoryFilterResource`, `ProviderProductRateResource`, `RateTitleResource`, `RejectReasonResource`, `SearchResource`, `Provider/Help/ProductResource`).

## Context & ground-check (Laravel origin/release)
- All 14 routes are public (`setLocale` only). `auth('api')` is read when a token is sent (favourites); otherwise `guest_token`.
- `home`: five sections — `sliders` (active sliders minus slider2/slider3), `sub_category` (active roots with children, by ordering, 5, each with 5 children recursively), `slider` (slider2), `products` (5 random listings with a live product, text `api.messages.most_orders`), `slider` (slider3).
- `providers` (`?city_id`, newest first), `providers/{user}` (DetailedProviderResource on **any** user: main categories with the chosen sub-categories, the user's owned products with every listing variant, reviews and favourites).
- `categories/{id}` (active children), `get_categories` (`?provider_id`: the provider's main categories narrowed to their sub-categories; otherwise active middle levels with children), `rate_titles`, `reject_reasons` (`?type`).
- `category/{id}/filter`: sizes (size roots), features of the category and its ancestors, min/max listing price, colours (colour roots), `sort` merged into `data`.
- `category/{id}/products`: listings of active verified products in the leaf categories; price/provider/colour/size/feature filters; sorts `top_rate`, `price_*`, `new_arrival`, `most_popular` (inner join on order lines), `recommended` (random), default newest variant; `paginate(16)`.
- `products/{id}`: ProductResource on the listing (colours, return policy setting, variant details with size, features, first image, favourite, rate, latest 5 reviews) plus the 6 newest listings of the product's first category.
- `products/search` (`type=product|provider`), `get_search_history`, `clear_search_history` (guest token), `provider/{user}/category/{category}/products` (Provider Help ProductResource of the user's own products).
- **.NET (exists vs missing)**:
  - Exists: `ProductLoader`, `CatalogData`, `CategoryCatalog`, `CategoriesFeatures`, `FindCategory`, the provider printers (`CatalogProduct`, `Media`, `Color`, `Size`), `ProviderResource`, `SimpleUser`, Slider/Search/Favourite/Rating/RateTitle/RejectReason entities.
  - Missing: the 14 routes, the client listing loader (favourites, reviews, sellers, feature names) and the client resources. `IAppDb` lacked `Sliders` and `RatingImages` (the context already had them).
- **Scope: extend-only** (no model change, no migration).

## Clarifications (self-answered, loop policy — owner may revisit)
- **Decision 1:** a variant without features prints `features: []`. Laravel's `FeatureResource::collection(null)` answered 500 (`providers/{user}`, `products/{id}`).
- **Decision 2:** the filter's features print the feature (`{id, name}`) with `value: null`. Laravel read `feature_id`/`value_id` from Feature models and always printed `{feature: null, value: null}`.
- **Decision 3:** `get_categories?provider_id=` an unknown user lists nothing (Laravel read `->id` of null: 500).
- **Decision 4:** the feature filter compares ids loosely (`"1"` matches `1`). Laravel's `whereJsonContains` cast both to strings, so ids stored as numbers (the dashboard's format) never matched.
- **Decision 5:** sorting uses the listing's first variant (lowest id) — what MySQL's `GROUP BY` without aggregate returned; `most_popular` keeps Laravel's inner join (only listings with order lines, most lines first).
- **Decision 6:** product search requires active and verified for description matches too. Laravel's ungrouped `orWhereTranslationLike('desc')` exposed inactive and unverified (pending, rejected) products to clients.
- **Decision 7:** without a `guest_token`, history is empty and clear deletes nothing. Laravel's `where('guest_token', null)` read — and deleted — every token-less search (the providers').
- **Decision 8:** `products/search` with another `type` answers an empty 200 body, as Laravel's `null` return.
- **Decision 9:** `products/{id}` for a product with no live category lists no related listings (Laravel: 500); a related/home list never prints a gone product (Laravel filtered them out).
- Kept from Laravel: `return_policy` is the raw setting (false when absent); listing `code` null; DetailedProviderResource's `user_id` 0 and `store_name` null; the home slider picks (with fewer than three sliders, Laravel's `not in (…, null)` leaves the list empty); `is_open` printed as an integer; review images keyed from 1; English `Top Rate ` (trailing space) translation.

## Requirements
- FR-001: the 14 routes match Laravel's statuses, envelopes, keys and value kinds (golden).
- FR-002: decisions 1–9.

## Success criteria
- SC-001: the S-039 golden recorded from Laravel (38 steps, en/ar, 404s) replays; every earlier replay still passes.
- SC-002: coverage gate at 100%; the S-039 handlers, loader and endpoints reach 100% from the S039 tests alone.
- SC-003: red demos prove decisions 1, 2, 4, 6 and 7.
