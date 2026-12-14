# Verification record: G-07 seed order limit and rating titles

| Check | Command / source | Result |
|---|---|---|
| Baseline | `g06-client-ban` @ 3373f82 (merged to `main` as d8e80b8, CI green #88) | — |
| Build | `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors (after the change and after the red-demo restore) |
| G07 facts + seeder suite | `--filter-trait Category=G07 R02` | 18/18 green, including `SeederTests.G07_…` (default catalogue) and `BuildingCatalogTests.G07_…` (building catalogue); the R02 count, money and `The_same_seed_reproduces_the_same_database` facts pass unchanged (decision 3: nothing else moved) |
| Unit project | `dotnet test --project tests/Ewan.UnitTests/…` | 1642/1642 (register fence: G-07 delivered, 0 open rows) |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean (exit 0) |
| Contract replay | `dotnet test --project tests/Ewan.ContractTests/…` (full) | 116/116 green; no delta needed (no golden reads seeded `limit_num` or rating titles) |
| Red demo | `evidence/red/R1-titles-reversed.txt` | Mapping reversed (3 stars → Excellent) → both G07 facts red (2 of 2); source restored, touched, rebuilt 0 warnings (`evidence/red/restored-build.txt`) |
| Coverage | — | Seeder code is in `Ewan.Infrastructure`, outside the coverage gate's scope (Domain, Application, API.Compat); every changed line runs in both G07 facts |
| Open points | `docs/open-points.md` | C17 closed (G-07); G-07 delivered; counts 0 / 147 / 100 / 247 |

## Deviations
- Only one red demo (the title rule); the order limit is a constant whose absence the same facts catch (`OnlyContain(l => l == 5)` over every variant). Owner rule 2026-12-10: red demos are risk-based.

## SC coverage
SC-1 build + format · SC-2 G07 on both catalogues · SC-3 R02 unchanged · SC-4 full replay 116/116 · SC-5 register 0 open, G-07 delivered.
