# Quickstart: S-016

## 1. Scoped tests
```bash
dotnet build Ewan.sln --no-incremental
dotnet test --solution Ewan.sln --no-build --filter-trait "Category=S016" --ignore-exit-code 8
dotnet test --solution Ewan.sln --no-build --filter-trait "Category=S003" --ignore-exit-code 8   # golden replay
```

## 2. Record dashboard goldens from Laravel (Docker)
```bash
dotnet run --project tools/Ewan.GoldenRecorder -- --laravel D:/Ewan-Laravel/Ewan-Laravel --story S-016
```

## 3. Red-first demos (`evidence/red/`)
| Demo | Mutation | Expected red |
|---|---|---|
| K1 | client list ordered oldest first | client goldens (exact) |
| K2 | `nullable` no longer skips a null value | rule evaluator unit test |
| K3 | phone-code cascade skipped | update behaviour test |
| K4 | dashboard group without the permission gate | permission refusal test |
