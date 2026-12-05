# Implementation Plan: Countries (S-016)

## Structure
| Path | Content |
|---|---|
| `src/Ewan.Application/Persistence/IAppDb.cs` | port: `Countries`, `CountryTranslations`, `Cities`, `Users`, `SaveChangesAsync` (grows per story) |
| `src/Ewan.Application/Validation/LaravelValidator.cs` | FR-005 rule evaluator (pure; `unique` through `IUniqueRule` callback) |
| `src/Ewan.Application/Features/Shared/Countries/CountryQueries.cs` | shared projections (translations per locale, image file) |
| `src/Ewan.Application/Features/{Client,Provider}/Countries/List/*` | US1 query + handler |
| `src/Ewan.Application/Features/Dashboard/Countries/{List,ListAll,Show,Cities,Store,Update,Destroy}/*` | US2–US4 |
| `src/Ewan.API/Endpoints/Countries/CountryEndpoints.cs` | 9 thin endpoints; resources → `PhpMap` (Compat) |
| `src/Ewan.API/Compat/Output/CountryResources.cs` | Simple/Full/App country resources, SimpleCity |
| `src/Ewan.Infrastructure/Data/AppDbContext.cs` | implements `IAppDb`; DI registers it |
| `tests/Ewan.ContractTests/Goldens/S-016/dashboard-countries/*` | recorded from Laravel (`tools/Ewan.GoldenRecorder --story S-016`) |
| `tests/Ewan.ContractTests/Replay/DotNetTarget.cs` | `minimal` = legacy minimal countries |

## Design notes
- Endpoints: client/provider groups `MapLaravelApi()`; dashboard `MapDashboard()` + `RequireLaravelAuth()` with the exact
  manifest URI templates (`{country}`), so the R-03 catalog matches.
- Dates: `created_at` stored UTC → Asia/Riyadh → `Y-m-d` (`LaravelDates`).
- Rule evaluator input = `LaravelInput.All` (+ files); attribute values by dotted path; `ConvertEmptyStringsToNull`
  already applied by the input middleware.
- Upload: `LaravelUploads.UploadImage(file, "country")` (S-011) → `ImageFile`; old file deleted through `IPublicDisk`.
- Destroy refusal: catch `DbUpdateException` from the FK restrict → 422 body (Compat `PhpJsonResult`).
- Provider-specific error classification: `IDbErrors` (Application) — `IsRestrictViolation` (MySQL 1451) and
  `IsUniqueViolation` (1062) — implemented in Infrastructure; handlers map only those to the 422 bodies.
- Writes run in one transaction (`IAppDb.BeginTransactionAsync`): country + translations + phone-code cascade (users and
  providers via `ExecuteUpdateAsync`); file operations follow FR-007b.
- Validation adapter `LaravelValidationData` (API) over `LaravelInput.All`; `PhpMap` arrays exposed as `IEnumerable`.

## Codex review (2026-12-05, gpt-6-astra, read-only)
Round 1: D1–D5 AGREE; CHANGES REQUIRED — provider cascade, delete baseline (Laravel hard-deletes and cascades), FE-3,
validation boundary/`unique`, nullable updates vs non-nullable columns, contract assertions, failure sequencing. All
accepted and folded into spec FR-007…FR-009 and these notes.
Round 2: 5/6 RESOLVED; sequencing must use the commit boundary (FR-007b rewritten) and every visible delta must be in
FE-3 with a regression case (FR-011 added).
Round 3: **SIGN-OFF** (both round-2 points resolved; no new blockers).
