# Implementation Plan: Harness and Cleanup (R-04)

## Structure
| Path | Change |
|---|---|
| `src/Ewan.Application/Identity/IUserDirectory.cs`, `src/Ewan.Infrastructure/Identity/UserDirectory.cs` | FR-001: `Model.User` from `AppDbContext` |
| `src/Ewan.API/Compat/Auth/LaravelAuth.cs` | FR-001: `Model.User`; `Login` takes it (id `long` → claim text) |
| `src/Ewan.Infrastructure/Identity/RedisRevocationStore.cs`, `RateLimiting/RedisRateLimitStore.cs` | FR-002: `RedisKeys` (`ewan:` keys, `Redis:Database`) |
| `src/Ewan.Application/Identity/IRevocationStore.cs` | FR-002 doc; `LaravelIdentityOptions` kept |
| `src/Ewan.Infrastructure/SideEffects/{LaravelSettings,NotificationWriter,FcmPushNotifier}.cs` | FR-003 on `AppDbContext` |
| `src/Ewan.Infrastructure/DependencyInjection.cs` | drop legacy registrations; `ServerVersion` kept (AppDbContext uses it) |
| `tests/Ewan.Golden/**` | FR-004: `StepResult` without Db/Redis; `DatabaseSnapshot`, `DbDiffer`, `RedisSnapshot`, `SharedMySql`, `HarnessConnection` move to the recorder (Laravel side still resets its DB) or go; comparer modes |
| `tests/Ewan.ContractTests/Replay/DotNetTarget.cs` | FR-005: migrated new schema + seeder |
| golden `*.golden.json` files | strip `db`/`redis` (one-off script, kept in `tools/`? no — run once, result committed) |
| deletions | FR-006 list |
| `tests/Ewan.UnitTests/Architecture/CoexistenceFenceTests.cs` | FR-007 |
| `frontend-handoff/FE-2-deleted-accounts.md`, docs | FR-008 |

## Design notes
- `Ewan.Golden` is shared by the recorder and the replay. Recording still runs Laravel against the legacy schema, so the
  recorder keeps resetting its MySQL — `SharedMySql`/`SeedLoader` move into `tools/Ewan.GoldenRecorder` (recorder-only),
  and `ScenarioRunner` takes a target that only resets and sends requests.
- The replay target resets by recreating the database from migrations once per fixture and re-seeding per scenario
  (`ResetAndSeedAsync` already drops and migrates; `SeedEmptyAsync` needs an empty migrated DB → the target calls the
  reset path that matches the seed name).
- Shape comparison is a pure function in `Ewan.Golden/Comparison/ShapeComparer` (100% gate on `Ewan.Golden`).
- Identity IDs: the new model uses `long`; the guard parses `sub` as `ulong` as before and refuses values above
  `long.MaxValue` (same as `StaffDirectory`).
