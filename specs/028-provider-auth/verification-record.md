# Verification Record: S-028

| Gate | Command | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean (the first full run caught one-line initializers in the new test file; fixed with `dotnet format whitespace`) |
| Migration | — | none: no model change (the seeder value is data, not schema) |
| Goldens | recorded from Laravel origin/release (`--scenario`) | register-verify-login 32 steps, edit-number 10; password-bearing steps sent as form (secret scan); tokens `<jwt>` (`data.token` and the incomplete-login `token`) |
| Replays | `Category=S003`, inside the full run | contract module passed (all active stories incl. the 2 S-028 scenarios and the matrix evidence check) |
| Scoped | `Category=S028` | unit 20/20; integration 13/13, run repeatedly (last after the coverage fix) |
| Full | unit / integration / contract, sequential | 1419 / 1419 pass, 0 failed, 0 skipped |
| Coverage | `tools/coverage-gate.ps1 -ResultsDirectory TestResults` | `PASS - 310 class(es) in scope at 100% line and branch` (the first full run flagged one branch line in `ResetProviderPassword`: an unverified account sending another account's code; integration case added) |

## Red-first demos (`evidence/red/`)
| Demo | Mutation | Red |
|---|---|---|
| R1 | `digits` ignores the length | `AuthRuleTests.Digits_needs_exactly_that_many_digits` |
| R2 | FormRequest message key not found | `AuthRuleTests.Form_request_messages_replace_the_default_for_their_attribute_and_rule` |
| R3 | an account without a store reads as step 2 | `ProviderAuthEndpointTests.Login_walks_laravels_branch_order` |
| R4 | arrears compares `>=` | `ProviderArrearsRuleTests` (2 rows red: equal balance and minimum) |

Each mutation was restored and the file touched.

## Corrections measured against Laravel
- second_step's provider `unique` rules ignore nothing: an identical repeat is a 422 (the first draft exempted the own store).
- check_code's `digits_between:10,23` rejects every 9-digit Saudi phone.
- An email that starts with digits is validated with the phone rules (`intval != 0`).
- The en lang file lacks `api.auth.code_is_true`; English answers the raw key.
- Expanded `category_ids.*` errors follow the other keys.

## Decisions (owner review)
1. The register step is derived: an account without a store is at step 1 (Laravel keeps the step on `users`).
2. One store per account: a repeated second step updates it in place; the wallet is created only when missing.
3. The simulation seeder writes `RegisterCompleteStep = 2` (was 3, a value nothing produces).
4. Categories on the one-table schema: the chosen ids replace the previous choice; parent links stay.

## Frontend
No changes needed.
