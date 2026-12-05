# Tasks: R-04 Harness and Cleanup

## Phase 1 — Tests first (red)
- [x] T001 [US1] Integration: guard/user directory on the new schema incl. soft-deleted user in `tests/Ewan.IntegrationTests/Identity/UserDirectoryTests.cs` (rewrite on `NewSchemaFixture`)
- [x] T002 [US2] Integration: revocation + limiter keys on Redis in `tests/Ewan.IntegrationTests/Identity/RedisKeysTests.cs`
- [x] T003 [US3] Unit: comparer exact/shape modes in `tests/Ewan.UnitTests/Golden/GoldenComparerTests.cs`
- [x] T004 [US4] Unit: coexistence fence in `tests/Ewan.UnitTests/Architecture/CoexistenceFenceTests.cs`
- [x] T005 [US3] Integration: side-effect services on the new schema in `tests/Ewan.IntegrationTests/SideEffects/SideEffectDatabaseTests.cs` (rewrite)

## Phase 2 — Moves (US1–US3)
- [x] T006 [US1] `IUserDirectory`, `UserDirectory`, `LaravelAuth` on `Model.User`; update unit tests `LaravelAuthTests`, `RateLimiterTests`, `DashboardAuthorizationFilterTests`
- [x] T007 [US2] `RedisKeys` options; `RedisRevocationStore`, `RedisRateLimitStore`; DI
- [x] T008 [US3] `LaravelSettings`, `NotificationWriter`, `FcmPushNotifier` on `AppDbContext`
- [x] T009 [US3] Golden model/comparer/runner (FR-004); strip `db`/`redis` from golden files
- [x] T010 [US3] Replay target on the new schema (FR-005); `SideEffectParityTests` seeds devices on the new schema; recorder keeps legacy reset (`SharedMySql`, `SeedLoader`, snapshots move to the recorder)

## Phase 3 — Removals (US4)
- [x] T011 Delete `laravel-compat/`, `src/Ewan.Gateway` (+ sln, test refs, fence), legacy `Persistence/`, `Domain/Entities/`, `IEwanConnectionFactory`, `ILaravelWrites`/`LaravelWrites`
- [x] T012 Delete retired tests/evidence/protocols (FR-006) and `tools/schema/session-parity-*`
- [x] T013 Docs + `frontend-handoff/FE-2-deleted-accounts.md` (FR-008)

## Phase 4 — Gates
- [x] T014 Build `--no-incremental` 0 warnings; full test suite; coverage gate; `dotnet format --verify-no-changes`
- [x] T015 Red demos C1–C4 → `specs/R04-harness-cleanup/evidence/red/`; verification record
