# Verification record: F-08

| Check | Command | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln` | 0 errors |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean (after line-ending/import fixes in 2 files) |
| Unit | `dotnet test --project tests/Ewan.UnitTests` | 1620/1620 |
| F-08 | `--filter-trait Category=F08` | 2/2 |
| Affected suites | F06–F08, S041–S044, S047, S052, Q04 | 32/32 |
| Full contract replay | `tests/Ewan.ContractTests` | 116/116 (87 registered deltas, `deltas/F-08.json`) |
| Red demos | `evidence/red/R1..R5` | all red |
| Dead code | every new type referenced outside its declaration | yes |
| Full suite + coverage gate | CI `build-test` | run 48617782407 **green** (PR #76) |
