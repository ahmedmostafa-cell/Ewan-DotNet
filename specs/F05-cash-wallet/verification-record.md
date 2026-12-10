# Verification record: F-05

| Check | Command | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln` | 0 errors |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean |
| Unit | `dotnet test --project tests/Ewan.UnitTests` | 1611/1611 |
| F-05 | `--filter-trait Category=F05` | 5/5 |
| Affected suites | F01–F05, R02, R03, S030–S032, S049, S050, Q04, Q05 | 76/76 (one S-049 test updated for decision 8: a provider's request now notifies staff) |
| Full contract replay | `tests/Ewan.ContractTests` | 115/115 (Q-05 superadmin-menu values regenerated for the cash keys) |
| Red demos | `evidence/red/R1..R5` | all red |
| Dead code | every new record referenced outside its declaration | yes |
| Full suite + coverage gate | CI `build-test` | run 48552887213 **green** (PR #73, merged ac543bc) |
