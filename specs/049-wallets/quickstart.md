# Quickstart: S-049

```
dotnet test --project tests/Ewan.IntegrationTests --filter-trait "Category=S049"
# golden: active-stories.txt = S-049, then
dotnet test --project tests/Ewan.ContractTests --filter-method "*Golden_replays_identically_on_dotnet"
```
