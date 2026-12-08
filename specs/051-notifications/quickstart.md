# Quickstart: S-051

```
dotnet test --project tests/Ewan.IntegrationTests --filter-trait "Category=S051"
# golden: active-stories.txt = S-051, then
dotnet test --project tests/Ewan.ContractTests --filter-method "*Golden_replays_identically_on_dotnet"
```
