# Deep Review: S-034 — provider products

**Reviewer:** Claude (self-review, approach A) · **Scope:** migration `ProviderListingFlags`, `Features/Products/*`, `ProviderProductEndpoints.cs`, `CategoryEndpoints`/`ColorSizeResources`/`CategoryCatalog` visibility changes, manifest + matrix, goldens `S-034/products/*`, `ProviderProductEndpointTests`.

## Ground-check
- 14 routes: catalogue products and filter are public (Laravel's Help/Filter groups); the rest require auth (`auth:api`).
- Migration SQL read: two `ADD` columns only; `is_active` NOT NULL DEFAULT TRUE (EF generated FALSE; corrected).
- Laravel recordings: 2 scenarios (catalog 26 steps, products 29 steps) + a probe proving the colour/size 500.

## Findings
| ID | Severity | Finding | Status |
|---|---|---|---|
| D1 | HIGH | Search took the lowest `provider_categories` row as the main category; the table also holds chosen sub-categories (S-028 decision 4). | Fixed: first root row; integration uses a lower-id sub-category row; red R5. |
| D2 | HIGH | Colour/size catalogue: Laravel 500. | Decision 2; integration; red R3. |
| D3 | HIGH | Listing deletes vs history. | Decision 3; integration (order line, rating, cart line, favourite); red R1. |
| D4 | MEDIUM | An update with `is_offer: null` passed validation and was saved; Laravel writes null into NOT NULL and fails. | Fixed: null `is_offer`/quantity/price → 422 `fail`; integration. |
| D5 | MEDIUM | Request arrays reach handlers as `PhpMap` unless read through `LaravelValidationData` (the filters matched nothing). | Fixed: filters passed as IDictionary views; integration. |
| D6 | MEDIUM | Image delete unscoped. | Decision 4; red R2. |
| D7 | LOW | Cart lines/favourites are deleted with `ExecuteDelete` before the listing's `SaveChanges`; a later failure would leave them deleted. | Accepted: the only refusals (history) are checked first; FK RESTRICTs are otherwise unreachable. |
| D8 | LOW | `show` is not scoped to the provider (Laravel). | Ported as is; integration documents it. |
| D9 | LOW | PR #36 coverage flakes traced to compiler branches (cached method-group delegate; await inside an expression) — fixed on #36 and noted for later stories. | Fixed upstream. |

**Verdict:** PASS once the full gate passes (see verification-record.md).
