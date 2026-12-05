# Implementation Plan: Content Pages (S-019)
| Path | Content |
|---|---|
| `src/Ewan.Domain/Model/Content.cs` + migration `ContentSlugs` | `ContentBlockTranslation.Slug` |
| `src/Ewan.Application/Persistence/IAppDb.cs` | + `ContentBlocks` |
| `src/Ewan.Application/Features/Content/ContentFeatures.cs` | `ContentType` (about/terms/privacy: route param, folder, desc rule), page, find, save, destroy |
| `src/Ewan.API/Endpoints/Content/ContentEndpoints.cs` | 15 routes from one map over the three types; per-type resources |
| `tests/Ewan.Golden/ScenarioRunner.cs` | captures through array indexes |
| `tests/Ewan.ContractTests/Goldens/S-019/*` | recorded from Laravel |
