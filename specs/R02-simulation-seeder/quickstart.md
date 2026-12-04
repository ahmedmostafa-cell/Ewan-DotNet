# Quickstart: R-02

## 1. Scoped tests
```bash
dotnet build Ewan.sln --no-incremental
dotnet test --solution Ewan.sln --no-build --filter-trait "Category=R02" --ignore-exit-code 8
```

## 2. Use it (local / dev only)
```bash
# PowerShell: $env:ConnectionStrings__Ewan = "Server=localhost;Port=3306;Database=ewan_sim;User=root;Password=<local>"
dotnet run --project tools/Ewan.Seeder -- reset --yes --scale small --seed 42
```
Prints the demo logins (test-only password).

## 3. Red-first demos (`evidence/red/`)
| Demo | Mutation | Expected red |
|---|---|---|
| D1 | VAT computed on `items − discount` instead of `items` | `OrderMathTests` + invariant test |
| D2 | skip the commission ledger entry for one delivered order | `Delivered_orders_post_sale_and_commission` |
| D3 | guard ignores `Production` | `SeedGuardTests` |
