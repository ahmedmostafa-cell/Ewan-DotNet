# Implementation Plan: S-040
| Path | Content |
|---|---|
| `Features/Products/FavouriteFeatures.cs` | `ClientFavourites` (viewer, verified-only) via `ClientCatalogLoader.ListingsAsync`; `ToggleFavourite` (route id overlaid on the body, FavRequest rules with an `exists` callback, V2 verified check, add/remove) |
| `Endpoints/Products/ClientCatalogEndpoints.cs` | the 4 routes; `FavouriteProductDetailResource` / `FavProductResource` printers reuse the S-039 printers |
| Golden `S-040/favourites/favourites` | recorded from Laravel (31 steps; provider token masked as jwt) |
| Integration `FavouriteEndpointTests` (S040) | 2 tests, 100% of the new code alone |
