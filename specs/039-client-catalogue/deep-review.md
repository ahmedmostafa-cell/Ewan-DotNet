# Deep Review: S-039 — client catalogue

**Reviewer:** Claude (self-review, approach A)

**Scope:** `ClientCatalogLoader.cs`, `ClientCatalogFeatures.cs`, `ClientCatalogEndpoints.cs`, `VariantView.Features`, `IAppDb` additions, golden `S-039/catalogue/client-catalogue`, S039 integration tests.

## Ground-check
- Laravel recording: home (en/ar), stores (city filter), store details, categories, get_categories (with and without provider), rate titles, reject reasons (type), filter (colour root, leaf with feature; ar), category products (provider, price range + sort, top rate, new arrival with guest token), product page (en/ar), product and provider search, history, clear one, clear all, provider category products, and the 404s.
- The recording needed variant features (Laravel 500 otherwise): the scenario stores them.
- Fixed queries per request: listings, products, favourites, reviews, sellers and feature names load in a constant number of queries per page.

## Findings
| ID | Severity | Finding | Status |
|---|---|---|---|
| D1 | HIGH | The first slider simplification kept `first is null` branches unreachable with data present. | Rewritten as positional picks (same result as Laravel's null comparisons); asserted with 0, 2 and 4 sliders. |
| D2 | MEDIUM | `SimpleProductResource` had a branch for a gone product that no list can reach (all filter live products). | Removed; commented. |
| D3 | MEDIUM | Seller lookups defaulted for ids never missing from the loaded map. | Indexer; owners default to 0 only when the column is null. |
| D4 | LOW | `(string)` casts used `?? ""`. | `PhpInput.Text` (PHP's cast). |
| D5 | LOW | The provider-search branch prints Provider/User/ProviderResource with the token user's categories and arrears, as Laravel. | Faithful; asserted. |

**Verdict:** PASS once the full gate passes (see verification-record.md).
