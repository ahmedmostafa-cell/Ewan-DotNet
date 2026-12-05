# Verification Record: S-017

| Gate | Command | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean |
| Goldens | recorded from Laravel origin/release (`--story S-017`), replayed on .NET | 4 S-017 scenarios (app lists + reads + update shape with pinned nulls; validation exact on `full+shipping-city`) pass; all 19 replays pass |
| Scoped | `Category=S017` | integration 13/13; validator unit 10/10 |
| Full | unit + contract + integration with coverage | 1207 / 1207 pass |
| Coverage | `tools/coverage-gate.ps1` | PASS — 173 classes at 100% line and branch |

## Red-first demos (`evidence/red/`)
| Demo | Mutation | Red |
|---|---|---|
| C1 | cities listed oldest first | `Apps_list_cities_of_a_country_and_all_cities` (after adding the order assertion) |
| C2 | `exists` always passes | `Exists_uses_its_own_check_and_runs_only_while_clean` |
| C3 | `shipping_price` never required | `Shipping_price_is_required_only_when_shipping_is_per_city_and_on` |
| C4 | dashboard group without the permission gate | `Dashboard_routes_need_staff_with_the_cities_permission` |

## Frontend
`frontend-handoff/FE-4-cities.md` — in-use delete refused; explicit nulls keep required fields. No dashboard change.
