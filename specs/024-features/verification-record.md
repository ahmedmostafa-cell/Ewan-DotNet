# Verification Record: S-024

| Gate | Command | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean |
| Migration | `FeatureFields` generated SQL read | `is_active tinyint(1) NOT NULL DEFAULT 1` (backfill corrected from the CLR default false) + `ordering int NOT NULL DEFAULT 0` |
| Goldens | recorded from Laravel origin/release (`--story S-024`; reads / validation / writes, seed-agnostic via captures) | 3 S-024 scenarios pass; all 41 replays pass |
| Scoped | `Category=S024` | integration 9/9; wildcard-fill unit tests pass |
| Full | unit / integration / contract, sequential (`--max-parallel-test-modules 1`) | 1324 / 1324 pass, 0 failed, 0 skipped |
| Coverage | `tools/coverage-gate.ps1` | PASS — 247 classes at 100% line and branch |

Note: the first full run failed 177 tests because Docker Desktop was not running. Every failure was a Testcontainers
fixture constructor (`DockerUnavailableException`), and there were no assertion failures. The run was repeated with Docker
up and passed in full.

## Red-first demos (`evidence/red/`)
| Demo | Mutation | Red |
|---|---|---|
| F1 | keyword search wrapped in `%…%` | `List_searches_whole_names_and_show_prints_values` |
| F2 | update without `values` saves instead of failing | `Writes_follow_feature_request_and_upsert_values` (200, not 422) |
| F3 | wildcard tail not filled | `Validation_data_reads_scalars_files_and_arrays_and_expands_wildcards` |
| F4 | delete-value not scoped to its feature | `Writes_follow_feature_request_and_upsert_values` (foreign value 200, not 404) |

## Frontend
`frontend-handoff/FE-7-features.md`.
