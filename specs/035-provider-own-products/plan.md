# Implementation Plan: S-035
| Path | Content |
|---|---|
| `Features/Products/OwnProductFeatures.cs` | index (filters, V2 verification, sorts), show, store, update in place, revisions + changed fields, delete |
| `Features/Products/ProductViews.cs` | `ProductReview` (verification state, live original) on `ProductView` |
| `Endpoints/Products/OwnProductEndpoints.cs` | 10 routes (V1 + V2); SimpleProductResource V1/V2; envelopes |
| `Endpoints/Products/ProviderProductEndpoints.cs` | shared Help ProductDetailResource / media printers |
| `Validation/LaravelValidator.cs` | `gt` / `lt` (Laravel 8 semantics) + unit tests |
| `Storage/LaravelUploads.cs`, `LocalPublicDisk.cs` | `IPublicDisk.Read` (revision image copies) |
| Goldens `S-035/products/{own-products,own-products-v2}` | recorded from Laravel |
| Integration `Products/OwnProductEndpointTests` | store with files, filters, refusals, in-place updates, revisions, deletes |
