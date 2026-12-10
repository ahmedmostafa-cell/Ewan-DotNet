# Verification record: F-02 assign, filter, print sheet

| Check | Command / source | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln` | 0 errors |
| F02 facts | `--filter-trait Category=F02` (integration) | 5/5 green |
| Coverage | F02 run with `--coverage`, merged per line | `AssignOrders` handler, `DeliverySheet`, the courier filter 100% line and branch from this suite |
| Affected suites | F01 F02 S046 S044 S045 S055 R02 R03 S031 S032 Q05 (orders, permissions, side bar, accountant) | 60/60 green |
| Unit project | whole project | 1589/1589 (catalog test: 10 additions) |
| Red demos | `evidence/red/R1..R5` | all red; sources restored, rebuilt clean |
| Goldens | scoped S-046 replay with `deltas/F-02.json` (39) | green; full contract replay first showed only the S-030 superadmin-menu deltas (the new `orders.assign_delivery` key) → regenerated after rebasing on F-01's merge; full contract replay **115/115** |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean before push |
| Full suite + coverage gate | CI `build-test` | PR #70 run 48498306925 **green** (merged 45a8841) |
