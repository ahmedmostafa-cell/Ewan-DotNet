# Implementation Plan: Cities (S-017)

| Path | Content |
|---|---|
| `src/Ewan.Application/Validation/LaravelValidator.cs` | `exists` rule (callback), presence-rule semantics |
| `src/Ewan.Application/Features/Cities/{CityQueries,CityCommands}.cs` | lists, page (10), show, districts, save, destroy |
| `src/Ewan.Application/Persistence/IAppDb.cs` | + `Districts` |
| `src/Ewan.API/Endpoints/Cities/{CityEndpoints,CityResources}.cs` | 10 routes; CityResource, SimpleDistrict, app city |
| `tests/Ewan.ContractTests/Goldens/S-017/*` | recorded from Laravel |
| `frontend-handoff/FE-4-cities.md` | in-use delete refused; nulls keep required fields |

Design notes: reuse S-016's `CountryResources.SimpleCity`/`Simple` (move shared resource helpers into one
`GeoResources` class); `shipping_on` read through `ISettings`.
