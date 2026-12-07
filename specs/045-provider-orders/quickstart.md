# Quickstart: S-045

```
dotnet test --project tests/Ewan.IntegrationTests --filter-trait "Category=S045"
# golden: active-stories.txt = S-045, then
dotnet test --project tests/Ewan.ContractTests --filter-method "*Golden_replays_identically_on_dotnet"
```
