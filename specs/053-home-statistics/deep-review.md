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
