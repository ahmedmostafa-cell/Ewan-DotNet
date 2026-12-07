# Quickstart: S-044

```
dotnet test --project tests/Ewan.IntegrationTests --filter-trait "Category=S044"
# golden: active-stories.txt = S-044, then
dotnet test --project tests/Ewan.ContractTests --filter-method "*Golden_replays_identically_on_dotnet"
```
