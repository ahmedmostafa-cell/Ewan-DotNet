# Quickstart: R-04

## 1. Scoped tests
```bash
dotnet build Ewan.sln --no-incremental
dotnet test --solution Ewan.sln --no-build --filter-trait "Category=R04" --ignore-exit-code 8
dotnet test --solution Ewan.sln --no-build --filter-trait "Category=S003" --ignore-exit-code 8   # golden replay
```
Full suite once before commit (removals touch every project).

## 2. Red-first demos (`evidence/red/`)
| Demo | Mutation | Expected red |
|---|---|---|
| C1 | `UserDirectory` uses `IgnoreQueryFilters()` | soft-deleted-user guard test |
| C2 | revocation store writes the old Laravel cache key | own-keys Redis test |
| C3 | comparer ignores a key missing in shape mode | shape comparer unit test |
| C4 | re-add a class in namespace `Ewan.Domain.Entities` | coexistence fence |
