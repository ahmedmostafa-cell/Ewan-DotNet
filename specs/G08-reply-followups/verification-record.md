# Verification record: G-08 front-end reply follow-ups

| Check | Command / source | Result |
|---|---|---|
| Baseline | `main` @ 68d38ba, CI green (#89) | — |
| Build | `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors (after the change and again before the commit) |
| Affected categories | `--filter-trait Category=G08 G06 G05 S047 Q06 S045` | 29/29 green |
| G08 facts | `--filter-trait Category=G08` (after the zero-credit case was added) | 2/2 green: `ReturnEndpointTests.G08_an_accepted_cash_return_credits_the_clients_wallet_once`, `ProviderOrderEndpointTests.G05_D15_a_status_the_store_cannot_set_is_refused_with_its_reason` |
| Unit project | `dotnet test --project tests/Ewan.UnitTests/…` | 1642/1642 (includes the `OPEN` register fence: final story G-08, counts 0 / 151 / 99 / 250) |
| Coverage | `--coverage` Cobertura, G08 + S047 + Q06 + Q04 + S044 | First run: `ReturnFeatures.cs:248` 3/4 (no zero credit) → zero-credit cash case added to the G08 test → 4/4; `OrderMoney.cs` new lines (`CreditCashReturnAsync`, `WalletIdAsync`, `CreditAsync`) all hit; the instalment branch (72–85) is covered by F06/F07 as before |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean (exit 0) after converting the edited files back to LF |
| Contract replay | full `dotnet test --project tests/Ewan.ContractTests/…` | 115/116: S-045 step 57 `status` 200 → 422 (expected, decision 1) → `deltas/G-08.json`; S-045 replayed again with `active-stories.txt` limited to S-045: 1/1 green (file restored). S-047 (returns with a delivered cash order) green without a delta |
| Red demo | `evidence/red/R1-cash-return-not-credited.txt` (owner rule: money always) | Cash credit removed → G08 test red ("Expected … 11.50M, but found 0.00M"); source restored from a copy, rebuilt 0 warnings (`evidence/red/restored-build.txt`) |
| Demo package | Drive `ewan-demo.sql` imported into a throwaway MySQL 8.0, then `dotnet Ewan.API.dll migrate` with this build | Imports clean; "Schema up to date." (history ends `20261210002350_ReturnRejectReason`); container removed |
| Open points | `docs/open-points.md` | `G05-D15-422` closed by G-08; `G08-BAN-AR`, `G08-CASH-RETURN`, `DEC-G08` closed; G-08 delivered and final |

## Deviations
- The full replay ran before the zero-credit test case was added; that change touches an integration test only (no source), so the replay result stands.
- The red demo built the integration project while the contract replay was running from its own `bin`; the replay was unaffected (115 green, the one expected difference).

## SC coverage
SC-1 build + format · SC-2 G08 2/2 · SC-3 affected categories + unit project · SC-4 changed lines covered · SC-5 replay with `deltas/G-08.json` · SC-6 open-points, FE-54, triage.
