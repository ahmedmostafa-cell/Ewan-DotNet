# Implementation Plan: S-039
| Path | Content |
|---|---|
| `Features/Products/ClientCatalogLoader.cs` | `CatalogViewer`, client listing/product views; one-pass loads of listings, owned products, favourites (user or guest), reviews (count + latest 5 with users, titles, images), sellers, feature names; JSON feature entries |
| `Features/Products/ClientCatalogFeatures.cs` | 15 handlers: home, stores, store details, categories, rate titles, reject reasons, price range, category products (filters, sorts), product page, product/provider search with history, history, clear, provider category products |
| `Endpoints/Products/ClientCatalogEndpoints.cs` | the 14 routes and the client resources; reuses provider printers |
| `ProductViews.cs` | `VariantView.Features` (raw JSON) |
| `IAppDb` | `Sliders`, `RatingImages` |
| Golden `S-039/catalogue/client-catalogue` | recorded from Laravel |
| Integration `ClientCatalogEndpointTests` (S039) | 7 tests, 100% alone |
