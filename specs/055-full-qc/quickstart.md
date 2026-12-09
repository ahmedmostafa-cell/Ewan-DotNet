# Quickstart: S-055

```
dotnet test --solution Ewan.sln --filter-trait "Category=S055"                       # flow suites
dotnet test --project tests/Ewan.ContractTests --filter-trait "Category=S003" --filter-trait "Category=S005"   # goldens + route gate
dotnet test --project tests/Ewan.IntegrationTests --filter-trait "Category=S012"     # push notifier
```

## Red demos (§3)
- R1 verify: restore `phoneCode = sentCode is null ? null : …` → flow fails at "verify" (404).
- R2 alias: remove the v2 `products/{id}` mapping → the flow fails at "product page" and the gate fact lists the route.
- R3 push: drop the catch around `AccessTokenAsync` → the flow fails at "cancel" (500) and the notifier test throws.
