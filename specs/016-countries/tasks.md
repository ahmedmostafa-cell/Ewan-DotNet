# Tasks: S-016 Countries

## Phase 1 — Foundation
- [x] T001 `IAppDb` port + `AppDbContext` implements it + DI (`src/Ewan.Application/Persistence/IAppDb.cs`)
- [x] T002 [P] Unit tests for the rule evaluator (`tests/Ewan.UnitTests/Validation/LaravelValidatorTests.cs`) — red
- [x] T003 Rule evaluator (`src/Ewan.Application/Validation/LaravelValidator.cs`)
- [x] T004 Seeder country data fix (FR-010); replay `minimal` countries (`DotNetTarget`)

## Phase 2 — US1 apps
- [x] T005 [US1] Client + provider list features and endpoints; client goldens activated (`active-stories.txt` S-016)

## Phase 3 — US2 dashboard reads
- [x] T006 [US2] index (keyword, paging), without_pagination, show, cities — features, resources, endpoints

## Phase 4 — US3/US4 writes
- [x] T007 [US3] store/update incl. translations, area, image, cascade
- [x] T008 [US4] destroy incl. in-use refusal
- [x] T009 Behaviour tests on MySQL (`tests/Ewan.IntegrationTests/Countries/CountryEndpointTests.cs`)

## Phase 5 — Contract
- [x] T010 Dashboard scenarios + Laravel recording (`Goldens/S-016/dashboard-countries/`), shape mode
- [x] T011 [US5] permission refusal tests for all 8 dashboard routes
- [x] T012 `frontend-handoff/FE-3-country-delete-in-use.md`

## Phase 6 — Gates
- [x] T013 build/format/full suite/coverage; red demos K1–K4; verification record
