# Verification Record: S-016

| Gate | Command | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean |
| Goldens | recorded from Laravel origin/release (`tools/Ewan.GoldenRecorder --story S-016`), replayed on .NET | 8 S-016 scenarios (5 client exact, reads + update shape, validation exact) — all pass |
| Scoped | `Category=S016` | unit 20/20 (validator, compat), integration 19/19 (endpoints on MySQL) |
| Full | unit + contract + integration with coverage | 1189 / 1189 pass |
| Coverage | `tools/coverage-gate.ps1` | PASS — 162 classes at 100% line and branch |
| Design | Codex gpt-6-astra read-only | SIGN-OFF (round 3) |

## Red-first demos (`evidence/red/`)
| Demo | Mutation | Red |
|---|---|---|
| K1 | lists ordered oldest first | 4 client goldens |
| K2 | `nullable` no longer skips null | `Non_implicit_rules_skip_absent_blank_and_nullable_null_values` |
| K3 | phone-code cascade skipped | update + collision + handler tests |
| K4 | dashboard group without the permission gate | `Dashboard_routes_need_staff_with_the_countries_permission` |

## Frontend
`frontend-handoff/FE-3-countries.md` — in-use delete refused, cascade collision refused, explicit nulls keep required
fields, fractional limit rounded. No dashboard change required.
