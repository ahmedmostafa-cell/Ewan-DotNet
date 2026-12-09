# FE-33 — Phone digit rules (Q-01)

No URL, request field or response shape changes. Five rules that held phones to 10–23 digits (so every 9-digit Saudi
number was refused — QC F104, F200, F212) now accept them:

| Route | Rule now | Error message when refused (en) |
|---|---|---|
| `POST provider/check_code` | the country's digit count (`country_id` → `phone_number_limit`), as provider sign-up | `The phone must be 9 digits.` |
| `POST provider/provider_data` (store phone) | the digit count of the phone code in effect: `country_id`'s, else the store's current code | `The phone must be 9 digits.` |
| `POST client\|provider/add_phone`, `verify_phone` | `phone_code`'s country, as client sign-up (966: 9 digits; 20: 10 digits, not starting with 0; others 8–15); digits only | `The phone must be exactly 9 digits for Saudi Arabia.` |
| `POST client\|provider/contact` | 8–23 digits | `The phone must be between 8 and 23 digits.` |

A country whose `phone_number_limit` is empty falls back to 8–23 on the first two routes. One leading `0` is still dropped
before the check (`0512345678` is 9 digits).

**Vue Provider — action needed (small):** `src/views/profile/Provider.vue` checks the store phone itself (yup
`storePhone`: 10–23 digits, `PROFILE.storePhoneRange`). The server now accepts the Saudi number the form refuses, so
the form still blocks it. Use the same per-code check the sign-up store step already uses (`views/auth/Details.vue`
`storePhone`, built on `phoneDigits` from `views/profile/phone.js`: 966 → 9, 20 → 10, otherwise 8–15), keyed on the
**store country** field: the API takes the code from `country_id` (else the store's current code), not from the sent
`phone_code`. The comment block above it (lines 118-130) also cites the old 10–23 rule.

**Flutter client:** no change (no length check on the phone-change or contact fields).
