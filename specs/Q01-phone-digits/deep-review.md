# Deep review: Q-01 phone digit rules (self-review, loop policy)

Scope read: `PhoneDigits.cs`; the four call sites (`ProviderAuthFeatures` check_code, `ClientAccountFeatures.PhoneInputAsync`,
`HelpFeatures.ContactRules`, `ProviderAccountFeatures` store update); `PhoneDigitRuleTests`; the two adjusted S-029 tests;
the three edited scenarios and their re-recorded goldens; `deltas/Q-01.json`; the matrix rows. Laravel: the five
FormRequests (spec table), `PhoneNumberByCountry`, `First/SecondStepForRegisterRequest`. Consumers: Flutter `release`
(update_profile, contact_us), Vue Provider `feature/ui-unified-shell` (CodeStep, Provider.vue, phone.js, Details.vue).

| # | Severity | Finding | Resolution |
|---|---|---|---|
| 1 | MEDIUM | Vue Provider `profile/Provider.vue` still checks 10–23 digits client-side, so the store phone fix is invisible in the portal until the FE changes. | FE-33 (reuse the sign-up store step's per-code check, keyed on the store country). |
| 2 | MEDIUM | Five scenarios contained steps that recorded the 10–23 refusal; three of them continued with 10-digit Saudi success flows that only Laravel accepts. | Success flows moved to Egyptian numbers (valid for both rules) and re-recorded from Laravel; the 23 remaining differences (7 steps) are exact deltas, measured from the replay, in `deltas/Q-01.json`. No recorded response was hand-edited. |
| 3 | LOW | add/verify_phone now use `numeric`, as client sign-up does; `numeric` admits a decimal form (`51234567.8` → 9 digits counted) that `digits_between` refused. | Kept for parity with sign-up, `edit_number` and both profile edits (the same edge exists there; the apps use a phone keyboard). Owner may tighten all of them together. |
| 4 | LOW | Provider add/verify_phone share the client handler and so use `phone_number_by_country` (966 → 9, 20 → 10, else 8–15), while provider sign-up uses `digits:<phone_number_limit>`. Both agree for the seeded countries (SA 9, EG 10). | Noted; one handler serves both apps as in S-029. |
| 5 | LOW | A country with no `phone_number_limit` would make provider sign-up's `digits:` refuse every phone. | The two provider routes here fall back to 8–23 instead (tested); sign-up itself is out of scope. |
| 6 | INFO | A `phone_code` that is not all digits is never spliced into the rule string (`9\|x` would otherwise inject a rule). | Tested (`Phone_change_refuses_numbers_the_country_does_not_allow`). |

Red demos R1–R4 (`evidence/red/`): each restores Laravel's `10,23` rule at one call site and fails its target tests; sources restored and rebuilt.
