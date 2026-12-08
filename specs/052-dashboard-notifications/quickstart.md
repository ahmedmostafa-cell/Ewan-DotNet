# Quickstart: S-052

```
dotnet test --project tests/Ewan.IntegrationTests --filter-trait "Category=S052"
# golden: active-stories.txt = S-052, then
dotnet test --project tests/Ewan.ContractTests --filter-method "*Golden_replays_identically_on_dotnet"
```
