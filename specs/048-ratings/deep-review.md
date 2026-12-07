# Deep review: S-048 ratings (self-review, loop policy)

Scope read: `RatingFeatures.cs`, `RatingEndpoints.cs`, `ClientOrderFeatures.cs` (`SummariesAsync`), `OrderMoney.cs` (`OrderQueries.Window`), `ClientCatalogEndpoints.cs` (`RatingImages`, `SimpleProvider`, emoji), `ClientOrderEndpoints.cs` (`SimpleOrder`), `ClientCatalogLoader.cs`/`ClientOrderView.cs` (decimal rate), `Catalogue.cs`, `AppDbContext.cs`, migration `RatingRateDecimal`, `Program.cs`, `RatingEndpointTests.cs`, golden scenario. Frontend: Ewan-Vue-Admin `feature/ui-unified-shell` `views/company/rates/index.vue`.

| # | Severity | Finding | Resolution |
|---|---|---|---|
| 1 | HIGH (Laravel) | Any client could rate any order and any product (no ownership, no line check) | Scoped `exists` (decision 1); red R1, R2 |
| 2 | HIGH (Laravel) | Unlimited repeat ratings let one buyer move a product's average | One rating per order line and user, a repeat replaces it (decision 2); red R3 |
| 3 | MEDIUM | `rate` stored as int truncated half stars (Laravel keeps 4.5 in the average) | Migration to decimal(3,2) (decision 4); red R4 |
| 4 | MEDIUM (Laravel) | Deleting a rating left it in the variant's `rate_avg` | Recomputed on delete, 0 when none left (decision 4); red R5 |
| 5 | LOW | `emoji` printed as a number in the S-039 review printer; Laravel's column is a string | Both printers print a string (golden-proven); red R7 |
| 6 | LOW | Replacing images on a repeat removed rows but leaves the old files on disk | Accepted (same as other image replacements in the codebase) |
| 7 | LOW | Unfiltered dashboard list total depends on the seed | Golden uses filtered/out-of-range pages; tests cover the unfiltered list |

No CRITICAL/HIGH open.
