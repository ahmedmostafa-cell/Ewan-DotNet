# Tasks: Simulation Seeder (R-02)
Tests tagged `[Trait("Category","R02")]`, written first (red), then implementation.

## Phase 1 — Setup
- [x] T001 Console project `tools/Ewan.Seeder/Ewan.Seeder.csproj` added to `Ewan.sln` (references Infrastructure)

## Phase 2 — Foundational
- [x] T002 [P] Unit tests `tests/Ewan.UnitTests/Orders/OrderMathTests.cs` (VAT, total floor at zero, commission, rounding)
- [x] T003 [P] Unit tests `tests/Ewan.UnitTests/Seeding/SeedGuardTests.cs` (Production refused, `--yes` required)
- [x] T004 `src/Ewan.Application/Orders/OrderMath.cs` (analysis A3)
- [x] T005 `src/Ewan.Infrastructure/Seeding/SeedGuard.cs`, `SeedOptions.cs`, `SeedData.cs`

## Phase 3 — US1/US2 realistic consistent data
- [x] T006 [US1] Integration tests `tests/Ewan.IntegrationTests/Seeding/SeederTests.cs`: coverage (FR-004), money (FR-005), delivery (FR-006), logins (FR-007), speed (FR-008)
- [x] T007 [US1] `src/Ewan.Infrastructure/Seeding/SimulationSeeder.cs` steps: reference/settings → people/roles → geography → catalogue (+ revisions) → carts/favourites/coupons → checkouts/orders/history/returns → delivery → payments/allocations/refunds → wallets → ledger/payouts/cash → content/notifications

## Phase 4 — US3 volume & repeatability
- [x] T008 [US3] Determinism test (same seed → same fingerprint; different seed → different) in `SeederTests.cs`
- [x] T009 [US3] Scale presets in `SeedOptions.cs`

## Phase 5 — US4 safety + tool
- [x] T010 [US4] `tools/Ewan.Seeder/Program.cs` (`reset`/`seed`, guard before connecting, prints demo logins)

## Phase 6 — Polish
- [x] T011 Red demos D1–D3 → `specs/R02-simulation-seeder/evidence/red/`
- [x] T012 `verification-record.md`, `deep-review.md`; ship
