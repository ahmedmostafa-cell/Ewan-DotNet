# Implementation Plan: S-036
| Path | Content |
|---|---|
| `Domain/Model/Catalogue.cs` + migration `ProductOrdering` | `Product.Ordering int?` (`ALTER TABLE products ADD ordering int NULL`) |
| `Features/Products/ProductRequestChecks.cs` | `ProductRequest` / `OwnProductRequest` refusals, extracted from S-035 and shared |
| `Features/Products/DashboardProductFeatures.cs` | index/all/category products/show/store/update/delete/image/variant/quantity handlers |
| `Features/People/DashboardProviderFeatures.cs` | provider show/store/update/products |
| `Features/People/PeopleViews.cs` | client views, extracted from S-033 and shared |
| `Features/Auth/ProviderAuthFeatures.cs` | `LinkCategoriesAsync`, shared by the dashboard store and update |
| `Endpoints/Products/DashboardProductEndpoints.cs` | 14 routes; ProductResource, SimpleProductResource, ProviderResource printers |
| Goldens `S-036/products/{dashboard-products,dashboard-provider}` | recorded from Laravel |
| Integration `Products/DashboardProductEndpointTests` | uploads, filters and sorts, feature formats, variant updates, deletes, provider store/update/products |
