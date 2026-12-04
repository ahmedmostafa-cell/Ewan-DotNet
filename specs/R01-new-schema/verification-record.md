# Verification Record: R-01

| Gate | Command | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean |
| Scoped tests | `dotnet test --solution Ewan.sln --no-build --filter-trait "Category=R01"` | 104/104 |
| Unit (full) | `dotnet test --project tests/Ewan.UnitTests --no-build` | 1043/1043 |
| Contract (full) | `dotnet test --project tests/Ewan.ContractTests --no-build` | 54/54 |
| Integration (full) | `dotnet test --project tests/Ewan.IntegrationTests --no-build` | 61/61 (was 18 red before deep-review issue 1) |
| Coverage | `tools/coverage-gate.ps1` on unit coverage | every `Ewan.Domain` class 100%; remaining classes need the integration/contract suites (CI) |
| Generated SQL read | `dotnet ef migrations script` | 81 tables, utf8mb4, `is_live` STORED, cascades only translations / cart→lines / role→links |

## Red-first demos (`evidence/red/`)
| Demo | Mutation | Red test | Restored |
|---|---|---|---|
| R1 | phone/is_live index non-unique (migration) | `Phone_and_email_are_unique_among_live_users_only` | green |
| R2 | refunds.operation_key non-unique | `Money_operations_cannot_be_recorded_twice` | green |
| R3 | `UpdatedAt` not stamped on update | `Timestamps_are_stamped_on_insert_and_update` | green |
| R4 | shared EF internal services | `New_and_legacy_contexts_build_their_models_in_either_order_in_one_process` (`sbyte` → `tinyint(1)` error) | green |

## Failing-set name diff
Full integration run before issue 1: 18 named failures, all legacy-context model validation (same exception); after the
fix: none. Unit `NoMigrationsFenceTests` (2) red under the retired rule → replaced per constitution 2.0.0.

## Deviations
Artifacts written after the code (owner flagged on 2026-12-04); from R-02 the pipeline runs before code. No frontend
impact (no endpoint changed) — no handoff.
