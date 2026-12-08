# Quickstart: S-050

```
dotnet test --project tests/Ewan.IntegrationTests --filter-trait "Category=S050"
# golden: active-stories.txt = S-050, then
dotnet test --project tests/Ewan.ContractTests --filter-method "*Golden_replays_identically_on_dotnet"
```
