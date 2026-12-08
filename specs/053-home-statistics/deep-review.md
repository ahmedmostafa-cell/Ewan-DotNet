# Deep review: S-053 statistics, provider home, provider reject reasons (self-review, loop policy)

Scope read: `HomeFeatures.cs`, `HomeEndpoints.cs`, `ProviderAuthEndpoints.cs` / `DashboardProductEndpoints.cs` / `ClientCatalogEndpoints.cs` (store image, reject reasons), `Program.cs`, `HomeEndpointTests.cs`, `LaravelPeriodsTests.cs`, golden scenario, matrix rows. Laravel: both `HomeController`s, `StatisticsResource`, `SimpleProviderResource`, `ProductMediaResource`, `Help/RejectReasonResource`.

| # | Severity | Finding | Resolution |
|---|---|---|---|
| 1 | MEDIUM | `daily` earnings compare `created_at` with the current second (Laravel's `where('created_at', now())`): practically always null. | Reproduced (decision 2), flagged for the owner; FE-29 note. |
| 2 | MEDIUM | Carbon's `subMonth()` overflows on the 31st: "monthly" is then the current month. | Reproduced in `LaravelPeriods.PreviousMonth`, unit-tested (red R7). |
| 3 | MEDIUM | The store-image expression existed three times (provider resource, dashboard product, client catalogue). | One helper (`ClientCatalogEndpoints.StoreImage`). |
| 4 | LOW | .NET-only revision products would inflate the product count and the home images. | Excluded (red R2, R5). |
| 5 | LOW | Laravel's GROUP BY image choice is MySQL's (first row); ties on `created_at` were unordered. | First image by id; ties by product id. |
| 6 | INFO | `products.count` can be negative; statistics ids are random. | Reproduced; FE-29. |

Red demos R1–R9 (`evidence/red/`): each mutation fails its target test; sources restored.

## Findings from the golden replay
| # | Severity | Finding | Resolution |
|---|---|---|---|
| 7 | MEDIUM | The golden comparer checked every array element against the first recorded one, so a fixed list of differently shaped entries (the provider home's four sections) could never match — not even Laravel against itself. | `GoldenComparer`: when the recorded elements differ in keys, the array is compared entry by entry and must have the same length; uniform arrays are unchanged (all 108 other contract tests still pass). Unit test `A_list_of_differently_shaped_entries_is_compared_entry_by_entry`. |
| 8 | LOW | The scenario's exact paths used index notation (`data.0.type`), which the comparer ignores. | Replaced with `[*]` paths. |
