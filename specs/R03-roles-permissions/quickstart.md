# Quickstart: R-03

## 1. Scoped tests
```bash
dotnet build Ewan.sln --no-incremental
dotnet test --solution Ewan.sln --no-build --filter-trait "Category=R03" --ignore-exit-code 8
```

## 2. Regenerate the catalog after a manifest change
```bash
python docs/dotnet-migration/tools/permission_catalog.py
```

## 3. Red-first demos (`evidence/red/`)
| Demo | Mutation | Expected red |
|---|---|---|
| P1 | `PermissionRules` ignores the account type | non-staff decision tests + filter test (client token) |
| P2 | drop the `index ← update` implication | implication test |
| P3 | filter fails open on an unmapped route | fail-closed filter test |
