# Verification record: F-07

| Check | Command | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln` | 0 errors |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean (after whitespace fixes in 3 files) |
| Unit | `dotnet test --project tests/Ewan.UnitTests` | 1617/1617 |
| F-06 + F-07 | `--filter-trait Category=F06/F07` | 5/5 (F-06 unchanged after the generalisation) |
| Affected suites | F05–F07, S043–S049, Q04 | 40/40 |
| Full contract replay | `tests/Ewan.ContractTests` | 116/116 |
| Red demos | `evidence/red/R1..R5` | all red |
| Dead code | every new type referenced outside its declaration | yes |
| Full suite + coverage gate | CI `build-test` | run 48595970886 **green** (PR #75) |
