# Analysis: S-028
| ID | Severity | Finding | Resolution |
|---|---|---|---|
| A1 | HIGH | `register_complete_step` lives on `users` in Laravel but on `providers` here, and step 1 creates no store. | Decision 1: derived step (no store → 1). Integration tests cover the step-1 store and the store-less account; red demo R3. |
| A2 | HIGH | The seeder's step 3 would lock every seeded provider out of login (403 `complete_your_register`). | Decision 3: seeder writes 2. |
| A3 | HIGH | `rules()` raises a 404 (`Country::firstOrFail`) before validation in both register steps. | `PhoneLimitAsync` runs before `ValidateAsync`; golden steps 0 and 17. |
| A4 | MEDIUM | LoginRequest's `messages()` overrides `phone.email` / `phone.exists`; Laravel skips `exists` once the attribute has failed. | Validator `messages` parameter (FR-001); golden step 8; red demo R2. |
| A5 | MEDIUM | `intval(phone) != 0` picks the phone rules, so an email that starts with digits is validated as a phone. | `PhpInput.IntVal` (unit tests); integration assertion. |
| A6 | MEDIUM | `is_pay_his_arrears` reads the AUTH user's wallet under PHP 8 loose comparison, false without an auth user (verify). | `ProviderArrearsRule` (unit table incl. absent setting and non-numeric minimum); red demo R4. |
| A7 | MEDIUM | second_step twice: Laravel's unique rules reject an identical repeat (recorded); a repeat with new data would add a second store. | Decision 2: one store, updated in place; integration test. |
| A8 | MEDIUM | `category_provider` sync + `provider_categories` updateOrCreate collapse into one table. | Decision 4; integration test (chosen sub replaced, parents kept). |
| A9 | LOW | check_code's `digits_between:10,23` rejects every 9-digit Saudi phone. | Reproduced (golden steps 11, 24); 10-digit Egyptian phones reach the handler in the integration tests. |
| A10 | LOW | The en lang file lacks `api.auth.code_is_true`, so English answers the raw key. | Reproduced (translator fallback). |
| A11 | LOW | Laravel's `dd()` / 422 catch blocks have no reachable exception source. | Not ported as branches. |
| A12 | LOW | The staff branch needs a staff account with a completed store (unreachable with Laravel data, since staff have step 1). | Kept for parity; integration test arranges it. |
