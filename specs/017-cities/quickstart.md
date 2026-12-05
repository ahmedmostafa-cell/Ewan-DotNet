# Quickstart: S-017
```bash
dotnet test --solution Ewan.sln --no-build --filter-trait "Category=S017" --ignore-exit-code 8
dotnet run --project tools/Ewan.GoldenRecorder -- --laravel D:/Ewan-Laravel/Ewan-Laravel --story S-017
```
Red demos: C1 cities listed oldest first (goldens) · C2 `exists` passes a missing id (unit) · C3 conditional
`shipping_price` never required (behaviour) · C4 no permission gate (behaviour).
