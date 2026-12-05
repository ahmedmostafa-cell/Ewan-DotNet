# Implementation Plan: S-025
| Path | Content |
|---|---|
| Domain + migration `RejectReasonFields` | type nullable, category_id FK, translation desc |
| `Features/Ratings/RateTitleFeatures.cs` | list/find/save/destroy (SET NULL on ratings) |
| `Features/Orders/RejectReasonFeatures.cs` | list (keyword, paged/all)/find/save/destroy (SET NULL on orders) |
| `Endpoints/RateTitles`, `Endpoints/RejectReasons` | 11 routes, resources |
| Goldens `S-025/{rate-titles,reject-reasons,validation}` | recorded from Laravel |
| `IntegrationTests/RateTitles`, `IntegrationTests/RejectReasons` | behaviour + permissions |
