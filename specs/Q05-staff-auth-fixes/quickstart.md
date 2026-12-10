# Quickstart: Q-05

## 1. Scoped tests
```bash
dotnet build Ewan.sln --no-incremental
dotnet test --solution Ewan.sln --no-build --filter-trait "Category=Q05" --ignore-exit-code 8
dotnet test --solution Ewan.sln --no-build --filter-trait "Category=R03" --filter-trait "Category=S009" --filter-trait "Category=S017" --filter-trait "Category=S018" --filter-trait "Category=S020" --filter-trait "Category=S022" --filter-trait "Category=S023" --filter-trait "Category=S024" --filter-trait "Category=S026" --filter-trait "Category=S027" --filter-trait "Category=S028" --filter-trait "Category=S030" --filter-trait "Category=S031" --filter-trait "Category=S035" --filter-trait "Category=Q01" --filter-trait "Category=Q02" --ignore-exit-code 8
```

## 2. Red-first demos (`evidence/red/`)
One per row: restore the old behaviour at one site; the row's Q05 fact goes red.
