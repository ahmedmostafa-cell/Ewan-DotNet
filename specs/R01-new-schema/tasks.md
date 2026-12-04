# Tasks: New Database Schema (R-01)
Tests tagged `[Trait("Category","R01")]`. `[x]` = present on the branch at ground-check; `[ ]` = remaining.

## Phase 1 — Setup
- [x] T001 Add `Microsoft.EntityFrameworkCore.Design` (central) + `dotnet-ef` local tool (`.config/dotnet-tools.json`)
- [x] T002 Update rev 4 rules: `docs/STORY-LOOP.md` §2/§4 (code-first migrations for the new schema, R/P/F story folders) and `.speckit/project.yml` (arch_docs + folder note)

## Phase 2 — Foundational (US3)
- [x] T003 [P] [US3] Base types `src/Ewan.Domain/Model/Base.cs`
- [x] T004 [P] [US3] People/access `src/Ewan.Domain/Model/People.cs` (§3.1, §7.4)
- [x] T005 [US3] Provider store image `Provider.ImageFile` in `src/Ewan.Domain/Model/People.cs` (§7.3 — analysis A1)
- [x] T006 [P] [US3] Geography `src/Ewan.Domain/Model/Geography.cs`
- [x] T007 [P] [US3] Catalogue incl. product revisions `src/Ewan.Domain/Model/Catalogue.cs` (§3.3, §7.1)
- [x] T008 [P] [US3] Cart/coupons/orders/returns/delivery `src/Ewan.Domain/Model/Commerce.cs` (§3.4–3.5, §7.9–7.10, §8.1)
- [x] T009 [P] [US3] Money `src/Ewan.Domain/Model/Money.cs` (§7.6–7.8, §8.4–8.6)
- [x] T010 [P] [US3] Content `src/Ewan.Domain/Model/Content.cs`

## Phase 3 — US1 build and trust
- [x] T011 [US1] `src/Ewan.Infrastructure/Data/AppDbContext.cs` conventions, keys, indexes, delete behaviour
- [x] T012 [US1] `src/Ewan.Infrastructure/Data/AppDbContextFactory.cs` + DI registration in `DependencyInjection.cs`
- [x] T013 [US1] `src/Ewan.Infrastructure/Data/TimestampInterceptor.cs`
- [x] T014 [US1] Regenerate `src/Ewan.Infrastructure/Data/Migrations/*_InitialSchema.cs` after T005; read the generated SQL
- [x] T015 [US1] Tests: migrations apply / no pending changes / rollback — `tests/Ewan.IntegrationTests/Data/NewSchemaTests.cs`

## Phase 4 — US2 the schema refuses bad data
- [x] T016 [US2] Tests: live-user uniqueness, money idempotency keys, receipt code, translations, restrict/cascade — `NewSchemaTests.cs`
- [x] T017 [US2] Unit tests: defaults, naming — `tests/Ewan.UnitTests/Data/ModelTests.cs`

## Phase 5 — Polish
- [x] T018 Red-first demos R1–R3 per `quickstart.md` §3 → `specs/R01-new-schema/evidence/red/`
- [x] T019 Coverage gate locally (`tools/coverage-gate.ps1`) + `dotnet format --verify-no-changes`
- [x] T020 `verification-record.md`; deep review → `deep-review.md`; ship
