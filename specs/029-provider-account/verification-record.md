# Verification Record: S-029

| Gate | Command | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean (one whitespace fix in the new test file) |
| Migration | — | none: no model change |
| Goldens | recorded from Laravel origin/release (`--scenario`) | store-less 6 steps, profile-and-store 18, account-settings 20; password-bearing steps as form fields; tokens `<jwt>`. The first recording pinned the whole `data.provider_data` (seed-dependent category names); split and re-recorded |
| Replays | S-029 alone, then `Category=S003` inside the full run | 3/3 S-029 scenarios pass; contract module passed |
| Scoped | `Category=S029` | integration 7/7, repeated after the coverage fix |
| Full | unit / integration / contract, sequential | 1429 / 1429 pass, 0 failed, 0 skipped |
| Coverage | `tools/coverage-gate.ps1 -ResultsDirectory TestResults` | `PASS - 314 class(es) in scope at 100% line and branch` (the first full run, 1429/1429, flagged two branch lines in `ProviderAccountHandlers`: the category-list test — simplified to the expanded ids — and a sent null coordinate — integration case added) |

## Red-first demos (`evidence/red/`)
| Demo | Mutation | Red |
|---|---|---|
| R1 | add_phone checks client accounts only | `Add_phone_refuses_a_phone_another_provider_holds` |
| R2 | the store response prints the stored coordinates | `Store_update_writes_sent_columns_answers_sent_coordinates_raw_and_replaces_categories` |
| R3 | category links not cleared | same test (re-run after the coverage edit) |
| R4 | a null `full_name` keeps the old value | `Profile_update_writes_sent_columns_clears_nulls_and_replaces_the_avatar` |

Each mutation was restored.

## Corrections measured against Laravel
- POST provider_data echoes sent coordinates raw (the in-memory model): a string stays a string, unrounded.
- Both store routes answer 500 for an account without a store.
- The profile phone rule falls back to the country's code while `phone_code` is not derived.
- `update_lang` answers " Updated Successfully" (leading space).

## Decisions (owner review)
1. A sent null in a NOT NULL column stores `''` / `false` (Laravel's non-strict connection).
2. The type-agnostic routes reuse the client handlers; add_phone checks duplicates among providers.
3. `delete_my_account` soft-deletes (S-027 decision 1; Laravel cascades the store, wallet and ledger).

## Frontend
No changes needed.
