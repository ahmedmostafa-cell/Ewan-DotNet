# Verification Record: R-04

| Gate | Command | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean |
| Scoped | `--filter-trait "Category=R04"` | unit 6/6, integration 5/5 |
| Golden replay | `Category=S003` (contract) | every active golden passes on the new schema |
| Full | unit + contract + integration, with coverage | 1142 / 1142 pass |
| Coverage | `tools/coverage-gate.ps1` | PASS — 146 classes in scope at 100% line and branch |

## Red-first demos (`evidence/red/`)
| Demo | Mutation | Red |
|---|---|---|
| C1 | `UserDirectory` ignores the soft-delete filter | `UserDirectoryTests.Finds_live_users_by_id_only` |
| C2 | revocation key back in Laravel's cache prefix | `RedisKeysTests.Revocation_and_throttle_write_only_ewan_keys` |
| C3 | shape comparer drops missing/extra keys | `ShapeComparisonTests.Kinds_and_keys_are_contract` |
| C4 | a class re-added in `Ewan.Domain.Entities` | `CoexistenceFenceTests.No_retired_namespace_or_type_is_compiled` |

## Removed
`laravel-compat/`, `src/Ewan.Gateway`, legacy `Persistence/` + `Domain/Entities` (80 classes), `IEwanConnectionFactory`,
`ILaravelWrites`/`LaravelWrites`, revocation/rate-limit/primitives contract tests + evidence + recorder protocols,
session-parity tooling, legacy-schema tests; packages Dapper, Respawn, Yarp.

## Frontend
`frontend-handoff/FE-2-deleted-accounts.md` (no app change expected — 401 already returns to login).
