# Verification record: F-01 delivery men

| Check | Command / source | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| F01 facts | `--filter-trait Category=F01` (integration) | 11/11 green |
| Coverage | F01 run with `--coverage`, merged per line | `DeliveryAgentHandlers` and `DeliveryAgentEndpoints` 100% line and branch from this suite alone |
| Affected suites | R02 R03 S030 S031 S032 Q05 S049 S055 (seeder, permissions, side bar, accountant) | 44/44 green |
| Unit project | whole project | 1584/1584 after the catalog test learned the approved additions (it first failed on the 7 new routes — expected) |
| Gates | `MatrixTests`, `RouteTableGateTests`, `Category=OPEN` | 13/13, 4/4, 16/16 |
| Red demos | `evidence/red/R1..R4` | all red (R1 after strengthening the test, see deep review #4); sources restored, rebuilt clean |
| Goldens | none (no Laravel route to record) | — |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean before push |
| Full suite + coverage gate | CI `build-test` | run 48475637600 failed (S-030 superadmin-menu deltas stale: the permission list grew); fixed in d0023d4 after a local full contract replay 115/115; run 48488304239 **green** |
