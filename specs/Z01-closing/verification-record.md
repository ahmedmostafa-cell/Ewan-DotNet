# Verification record: Z-01

| Check | Command | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln` | 0 errors |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean |
| Unit (incl. register fence OPEN) | `dotnet test --project tests/Ewan.UnitTests` | 1620/1620; register 0 open of 223 |
| City suites | `--filter-trait Category=Z01/S017` | 12/12 |
| Full contract replay | `tests/Ewan.ContractTests` | 116/116 (2 deltas, `deltas/Z-01.json`) |
| Front-end code check | three read-only passes over Admin 55cb22a, Provider cb2093a, Flutter 15ae214 | per-row state in FE-47 |
| Full suite + coverage gate | CI `build-test` | run 48641334340 **green** (PR #77) |
