# Quickstart: S-018
```bash
dotnet test --solution Ewan.sln --no-build --filter-trait "Category=S018" --ignore-exit-code 8
dotnet run --project tools/Ewan.GoldenRecorder -- --laravel D:/Ewan-Laravel/Ewan-Laravel --story S-018
```
Red demos: D1 districts oldest first · D2 `city_id` filter ignored · D3 update requires names again · D4 no permission gate.
