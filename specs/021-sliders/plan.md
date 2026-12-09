# Implementation Plan: Dashboard Sliders (S-021)
| Path | Content |
|---|---|
| `src/Ewan.Domain/Model/Content.cs` + migration `SliderSlugs` | `SliderTranslation.Slug` |
| `src/Ewan.Application/Features/Sliders/SliderFeatures.cs` | rules, page/find/save/delete handlers, V2 check, `SliderJson` (PHP json_encode + id read-back) |
| `src/Ewan.Application/Features/Products/DashboardProductFeatures.cs` | `DashboardProductsByIds` (`whereIn` for `products`) |
| `src/Ewan.API/Endpoints/Sliders/SliderEndpoints.cs` | 7 routes (+PATCH), `SimpleSliderResource`, `SliderResource`, shared `Image` |
| `src/Ewan.API/Endpoints/Products/ClientCatalogEndpoints.cs` | home slider image via `SliderEndpoints.Image` |
| `tests/Ewan.ContractTests/Goldens/S-021/dashboard-sliders/*` | recorded from Laravel (17 steps) |
| `tests/Ewan.IntegrationTests/Sliders/SliderEndpointTests.cs` | behaviour, images, V2, permissions |
