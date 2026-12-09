# Plan: Q-01

- `Features/Auth/PhoneDigits.cs` — the one declaration of the fixed rules: `AnyCountry` (`digits_between:8,23`),
  `ByCountry(code)` (`phone_number_by_country:<code>`, non-digit codes never spliced in), `ByCountryLimitAsync(db, code)`
  (`digits:<phone_number_limit>`, else `AnyCountry`).
- Call sites: `ProviderAuthHandlers` check_code; `ClientAccountHandlers.PhoneInputAsync` (client + provider add/verify
  phone); `HelpHandlers.ContactRules` (both contact forms); `ProviderAccountHandlers` store update.
- Goldens: deltas in `tests/Ewan.ContractTests/deltas/Q-01.json` for the steps whose answer changes alone; the 10-digit
  Saudi success flows in `phone-and-delete`, `account-settings` and `profile-and-store` move to Egyptian numbers and are
  re-recorded from Laravel.
- Tests: `PhoneDigitRuleTests` (Trait Q01); two S-029 tests that saved 10-digit Saudi numbers now use 9 digits.
- Docs: traceability rows `branch:Q-01:*`, `frontend-handoff/FE-33-phone-digits.md`.
