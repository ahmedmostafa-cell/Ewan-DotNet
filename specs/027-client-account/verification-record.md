# Verification Record: S-027

| Gate | Command | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean |
| Migration | `dotnet ef migrations script ClientLocation OrderAddressSetNull` read | drops `FK_orders_addresses_address_id`, re-adds it `ON DELETE SET NULL`; nothing else |
| Goldens | recorded from Laravel origin/release (`--scenario`) | profile-flow 19 steps, phone-and-delete 16, address-flow 24; password-bearing steps sent as form (secret scan); tokens `<jwt>` |
| Replays | `Category=S003` | 53/53 pass (incl. the 3 S-027 scenarios) |
| Scoped | `Category=S027` | 11/11 pass (unit + integration), run twice |
| Full | unit / integration / contract, sequential | 1384 / 1384 pass, 0 failed, 0 skipped |
| Coverage | `tools/coverage-gate.ps1` | `PASS - 292 class(es) in scope at 100% line and branch` (first full run flagged 6 branch lines in the two handlers; integration cases added) |

## Red-first demos (`evidence/red/`)
| Demo | Mutation | Red |
|---|---|---|
| R1 | closure message without `makeReplacements` | `Custom_closure_rules_fail_with_their_own_message_after_the_string_rules` |
| R2 | store answers the stored (rounded) coordinates | `Default_address_moves_and_a_null_is_default_clears_it` (24.7123 vs 24.71234567) |
| R3 | a null `is_default` rejected | same test (500 vs 200) |
| R4 | toggle answers the old value | `Notification_toggle_flips_and_answers_the_new_value` |

Each mutation was restored and the file touched.

## Corrections measured against Laravel
- A null `is_default` answers 200 and clears the default; the first draft's 422 assumption was wrong.
- The en lang file names `old_password` (and other attributes) in Arabic.
- The 401 body is Arabic whatever the locale (existing compat).

## Decisions (owner review)
1. `delete_my_account` soft-deletes and removes devices (Laravel hard-deletes).
2. `orders.address_id` is `ON DELETE SET NULL`, as in Laravel (the new schema had RESTRICT).

## Frontend
No changes needed.
