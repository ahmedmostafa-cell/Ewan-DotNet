# Quickstart: R-01

## 1. Scoped tests
```bash
dotnet build Ewan.sln --no-incremental
dotnet test --solution Ewan.sln --no-build --filter-trait "Category=R01" --ignore-exit-code 8
```
Docker must be running (Testcontainers MySQL 8.0).

## 2. Inspect the schema
```bash
dotnet ef migrations script --project src/Ewan.Infrastructure --context AppDbContext --no-build -o r01.sql
```

## 3. Red-first demos (save output under `evidence/red/`, restore, touch, rebuild)
| Demo | Mutation | Expected red |
|---|---|---|
| R1 | remove the `(AccountType, PhoneCode, Phone, IsLive)` unique index and regenerate the snapshot | `Phone_and_email_are_unique_among_live_users_only` |
| R2 | remove the `refunds.operation_key` unique index | `Money_operations_cannot_be_recorded_twice` |
| R3 | stamp `CreatedAt` only (not `UpdatedAt`) on Modified | `Timestamps_are_stamped_on_insert_and_update` |
