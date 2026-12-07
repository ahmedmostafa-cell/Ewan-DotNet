# Plan: S-048

- Migration `RatingRateDecimal`: `Rating.Rate` `decimal` (precision 3,2); `ReviewView`/`ClientOrderLine` rate as decimal.
- `Features/Ratings/RatingFeatures.cs`: `ListVariantRatings`, `StoreRating` (decisions 1, 2, 4), `ShowRating`, `ListOwnRatings` (client / provider), `ListDashboardRatings`, `ShowDashboardRating`, `DeleteDashboardRating` (decision 4); one loader (`RatingView`: rater, store, title, listing, order summary).
- Reuse: `ClientOrderHandlers.SummariesAsync` (extracted from the client order list), `OrderQueries.Window` (extracted from the S-044 date filter), `ProductLoader.ListingsAsync`, `ClientCatalogEndpoints.RatingImages`/`SimpleProvider`, `ClientOrderEndpoints.SimpleOrder`, `ProviderProductEndpoints.SimpleProduct`.
- `Endpoints/Ratings/RatingEndpoints.cs`: the 8 routes and the three resources; `Program.cs` maps them.
- S-039 review printer prints `emoji` as a string (same column, proven by the S-048 golden).
- Golden `S-048/ratings` (seed `full+checkout+media`); `RatingEndpointTests` (Trait S048).
