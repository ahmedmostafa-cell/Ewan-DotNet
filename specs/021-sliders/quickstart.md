# Quickstart: S-021
```bash
dotnet test --project tests/Ewan.IntegrationTests/Ewan.IntegrationTests.csproj --no-build --filter-trait "Category=S021"
dotnet test --project tests/Ewan.ContractTests/Ewan.ContractTests.csproj --no-build --filter-trait "Category=S003"
dotnet run --project tools/Ewan.GoldenRecorder -- --laravel D:/Ewan-Laravel/Ewan-Laravel --story S-021
```
Red demos: P1 V2 check removed · P2 own ordering taken on v1 update · P3 replaced image kept · P4 no gate.
