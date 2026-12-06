# Deep Review: S-036 — dashboard products + dashboard provider

**Reviewer:** Claude (self-review, approach A)

**Scope:**
- `DashboardProductFeatures.cs`, `DashboardProviderFeatures.cs`, `DashboardProductEndpoints.cs`
- Shared extractions: `ProductRequestChecks`, `PeopleViews`, `LinkCategoriesAsync`, `FeatureEndpoints.Value`
- Migration `ProductOrdering`
- Goldens `S-036/products/*`, `DashboardProductEndpointTests`

## Ground-check
- 14 routes, all under the dashboard group with Laravel auth. All 14 are already in `dashboard-permissions.json` with matching templates (`{product}`, `{detail}`, `{image}`, `{provider}`, `{id}`).
- One model change: `Product.Ordering int?`. Migration SQL read: `ALTER TABLE products ADD ordering int NULL;`.
- Laravel recordings: 2 scenarios (products, provider).
  - Seed products 1 and 4 carry int `features` (Laravel 500 in `FeatureResource`), so the lists filter to clean rows.
  - Steps 29–30 record the kept `root(null)` 500.
  - The provider `PUT 999999` step (Laravel 500) is dropped; decision 8 answers 404, which integration covers.

## Findings
| ID | Severity | Finding | Status |
|---|---|---|---|
| D1 | HIGH | Updates naming an existing detail always failed in Laravel (unknown column). | Decision 5; red R2. |
| D2 | HIGH | `image_id` was looked up unscoped, so another product's image could be replaced. | Decision 5 (404); red R3. |
| D3 | HIGH | `sort` reached `orderBy` raw. | Decision 2 whitelist; integration covers every column and both directions. |
| D4 | MEDIUM | The first replay failed on `data[*].parent`: the .NET simulation seed has a pending revision of provider 6's product, Laravel's seed does not. | Golden step narrowed to `provider_id=6&verification_status=verified` and re-recorded from Laravel (no hand edits). |
| D5 | MEDIUM | Provider store/update phone handling (store phone, phone code reset). | Decisions 7, 8; red R4, R5. |
| D6 | MEDIUM | Dead branches found by coverage: `NeedsVerification`'s `bool` case (query values are strings), `phoneCode ?? ""` (country_id passed `exists`), `provider_phone_code ?? store.PhoneCode` (the overlay already falls back). | Removed, with comments stating the invariant. |
| D7 | LOW | The `DbUpdateException` catches are reachable: an unknown `provider_id` (FK) for products; `lat` beyond decimal(10,7) for provider updates. Laravel's provider **store** `dd($e)` 500 becomes the 422 body. | Kept (Laravel's catch); both paths tested. |
| D8 | LOW | `dashboard.messages.something_went_wrong_please_try_again` is Arabic in Laravel's **en** file too. | Faithful; tests assert `status: fail`, not the text. |
| D9 | LOW | A soft-deleted account's email is reusable (store rule `deleted_at,NULL` and the live-rows index). | Faithful; tested. |
| D10 | LOW | The spec first described the index keyword as "code = OR name/desc"; Laravel's is name OR desc. | Spec corrected; the code was right. |
| D11 | LOW | Decision 1's grouping is structural in LINQ, so a mutation cannot show it red. | Recorded (analysis A10). |

**Verdict:** PASS once the full gate passes (see verification-record.md).
