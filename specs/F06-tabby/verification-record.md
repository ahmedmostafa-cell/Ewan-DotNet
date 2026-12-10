# Verification record: F-06

| Check | Command | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln` | 0 errors |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean (after one whitespace fix in `TabbyGateway.cs`) |
| Unit | `dotnet test --project tests/Ewan.UnitTests` | 1616/1616 |
| F-06 | `--filter-trait Category=F06` | 3/3 |
| Affected suites | F05, F06, S043–S049, Q04 | 38/38 |
| Full contract replay | `tests/Ewan.ContractTests` | 114/115 → matrix evidence for the partial test file; resolver fixed → matrix 14/14 (no golden delta: Tabby is off in the replay) |
| Red demos | `evidence/red/R1..R5` | all red |
| Dead code | every new type referenced outside its declaration | yes |
| Full suite + coverage gate | CI `build-test` | run 48577795168 **green** (PR #74, merged a9147da) |
