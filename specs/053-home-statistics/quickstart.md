# Quickstart: S-053

```
dotnet test --solution Ewan.sln --filter-trait "Category=S053"
# golden: active-stories.txt = S-053, then
dotnet test --project tests/Ewan.ContractTests --filter-method "*Golden_replays_identically_on_dotnet"
```
