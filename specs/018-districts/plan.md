# Implementation Plan: Districts (S-018)
| Path | Content |
|---|---|
| `src/Ewan.Domain/Model/Geography.cs` | `District.ShortName`, `District.PostalCode`, `DistrictTranslation.Slug` |
| `src/Ewan.Infrastructure/Data/Migrations/*_DistrictFields.cs` | additive columns (generated SQL read before commit) |
| `src/Ewan.Infrastructure/Seeding/SimulationSeeder.cs` | district short names / slugs |
| `src/Ewan.Application/Features/Districts/DistrictFeatures.cs` | lists, page (keyword + city_id), show, save, destroy |
| `src/Ewan.API/Endpoints/Districts/DistrictEndpoints.cs` | 7 routes; SimpleDistrict moved here and reused by S-017's city/districts |
| `tests/Ewan.ContractTests/Goldens/S-018/*`, `deltas/S-018.json` | recorded goldens; update-validation delta |
| `frontend-handoff/FE-5-districts.md` | relaxed update validation; in-use delete refused |
