# Implementation Plan: S-034
| Path | Content |
|---|---|
| `Domain/Model/Catalogue.cs` + migration `ProviderListingFlags` | `provider_listings.is_active` (NOT NULL, existing rows TRUE) and `ordering` (NULL) |
| `Application/Persistence/IAppDb.cs` | ProductVariants, ProductImages, Searches, CartItems, OrderItems |
| `Features/Products/ProductViews.cs` | product / variant / listing views, `CatalogData`, `ProductLoader` |
| `Features/Products/ProviderCatalogFeatures.cs` | catalogue products + filters, search, history, product categories |
| `Features/Products/ProviderListingFeatures.cs` | products index, show, store/update (ProductRequest), deletes, image delete |
| `Features/Categories/CategoryCatalog.cs` | public `LastLevel` |
| `Endpoints/Products/ProviderProductEndpoints.cs` | 14 routes; Help/ProductResource, ProviderProductDetailResource (product and listing-variant forms), ProviderProductResource, SimpleProductResource, Help/Product CategoryResource, filter resources |
| `Endpoints/Categories/CategoryEndpoints.cs` | the tree printer shared with the provider route |
| Manifest + matrix | decision 5 moves; evidence for the 14 routes |
| Goldens `S-034/products/{catalog,products}` | recorded from Laravel |
| Integration `Products/ProviderProductEndpointTests` | filters, search, saves, deletes |
