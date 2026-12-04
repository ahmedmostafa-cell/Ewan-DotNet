# Verification Record: R-02

| Gate | Command | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean |
| Scoped | `--filter-trait "Category=R02"` (unit 9, integration 10) | all pass |
| Unit / Contract / Integration (full) | `dotnet test --project tests/<p> --no-build` | 1052 / 54 / 71 pass |
| End-to-end tool | `dotnet run --project tools/Ewan.Seeder -- reset --yes --scale medium --seed 42` on a throwaway MySQL 8 | 173 users, 755 orders, 579 payments, 706 ledger entries, 278 wallet tx in 87.9 s; demo logins printed |
| Refusals | no `--yes`; `DOTNET_ENVIRONMENT=Production`; `seed` on a filled DB | exit 2 with the refusal message each time |

## Red-first demos (`evidence/red/`)
| Demo | Mutation | Red |
|---|---|---|
| D1 | VAT on items − coupon | `OrderMathTests` (2) |
| D2 | commission skipped for every 5th delivered order | `Delivered_orders_post_sale_and_commission_and_payouts_never_exceed_earnings` |
| D3 | guard ignores `Production` | `SeedGuardTests` (2) |

## Deviations
None. No frontend impact (no endpoint).
