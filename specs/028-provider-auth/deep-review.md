# Deep Review: S-028 (self-review, approach A)
**Verdict: PASS** once the full gate below holds. Every finding was fixed in this story.

| # | Severity | Finding | Fix / evidence |
|---|---|---|---|
| 1 | HIGH | The simulation seeder wrote `RegisterCompleteStep = 3`. Every seeded provider would answer 403 `complete_your_register` (Laravel's complete value is 2). | Decision 3: seeder writes 2. |
| 2 | HIGH | First draft let second_step's provider `unique` rules ignore the caller's own store. Laravel passes `NULL` (no ignore), so an identical repeat is a 422. | Exclusion removed; golden step 20 (repeat → 422 email + phone taken). |
| 3 | HIGH | The register step lives on `users` in Laravel and on `providers` here. | Decision 1: derived step; integration test (no store, step-1 store); red demo R3. |
| 4 | MEDIUM | Both resources had "token when present" and "no auth user" arms that no caller can reach (gate: per-module 100%). | Resources take a token and the account; verify passes no auth user to `ProviderArrears`. `FindProviderStore` is non-nullable (both callers hold a store). |
| 5 | MEDIUM | edit_number's unique rule compared a missing phone code with NULL, while Laravel compares with `''`. | `?? ""`, as in S-026. |
| 6 | MEDIUM | The validator had no `digits` rule and no FormRequest `messages()` overrides. | FR-001 with unit tests; golden step 8 (`phone.email` override, `exists` skipped after a failure); red demos R1–R2. |
| 7 | MEDIUM | `intval(phone) != 0` makes a digit-led email go through the phone rules. | `PhpInput.IntVal` (PHP 8 semantics, unit table); integration assertion. |
| 8 | LOW | Integration tests first used 8-digit Egyptian phones and digit-led emails, and assumed `api.auth.code_is_true` was translated in English. | Corrected to the measured behaviour (10 digits; raw key in en). |
| 9 | LOW | Laravel's `dd()` / 422 catch blocks have no exception source after validation. | Not ported (A11). |

Laravel parity confirmed by recording:
- `first_step` / `second_step` without a country → 404 before any rule.
- `dev_message` is a number after register and a string after edit_number / resend.
- `check_code` rejects 9-digit phones.
- verify answers `is_pay_his_arrears: false`.
- An incomplete login returns a usable token with `register_complete_step: 1`.
- Expanded `category_ids.*` errors follow the other keys.
- edit_number on a verified account → 404.
