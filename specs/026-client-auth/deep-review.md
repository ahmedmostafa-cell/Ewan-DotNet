# Deep Review: S-026 Client auth

> **SELF-REVIEW** (loop approach A).

## A. Verdict
**PASS**. Every finding below is fixed on the branch or recorded as a decision for the owner to review.

## B. Findings
Issue 1: [HIGH] `devices.device_token` is unique on the new schema. In Laravel, `firstOrCreate` per user allowed one
token on two accounts. A second account logging in on the same phone answered 500 (found by the integration tests:
`Duplicate entry 'device-a'`). Fixed by decision 2: the token's row moves to the account that logged in or verified,
and its type is updated when one is sent. Tested for login (a moved row) and for verify (kept, moved, added).
Issue 2: [HIGH] Rule parameters were split on commas, which broke the password regex `.{8,}`. That gave a 500
("regex flag '^'"), not 422. `regex` now keeps its parameter whole, as Laravel's `parseParameters` does (red demo R3).
Issue 3: [HIGH] The two legacy S-026 goldens (login, forgot-sms) logged in a user that only the old recorder seed has, so
they failed the replay on the new seed. Both now register their own account first and were re-recorded from Laravel
(not edited by hand). The S-012 SMS parity test reads the re-recorded step.
Issue 4: [MEDIUM] `dev_message` type differs per route: a number for register and login, a string for resend and
edit_number. Both are pinned by goldens with exact paths (red demo R1).
Issue 5: [MEDIUM] Laravel login writes `locale = NULL` when none is sent. Decision 1 keeps the account's locale,
because the column is non-null and notifications need a language. No response changes.
Issue 6: [MEDIUM] Guest cart merge has no `carts.provider_id` on the new schema. The provider is derived from the
cart's items. Tested: same provider (summed and capped at stock), another provider (guest cart dropped), no user cart
(created), no guest cart.
Issue 7: [LOW] Unreachable branches (a lookup after an `exists` rule that already guarantees the row; guards that the
rules already enforce) were removed. This keeps the 100% branch gate honest. Lookups that Laravel can actually fail
(verify with another account's code, resend with a phone/code mismatch, forgot for a provider, reset before
validation) are tested for 404.
Issue 8: [LOW] `reset_password` with a code that matches no branch answers success and changes nothing, as Laravel
does (red demo R4). This is documented for the owner as a Laravel quirk kept for parity.
Issue 9: [INFO] R-08 (the OTP is returned in `dev_message` / `data.code`) is reproduced per approved design rule 2. It
remains an owner escalation.

## C. Checks
- Ground-check: Laravel controller, 9 FormRequests, SimpleUserResource, client CountryResource, helpers
  (`filter_mobile_number`, `send_sms`, `favGuestAndUser`, `addGuestDataToUserCart`), and analysis 02 §4.1 were read.
- Migration `ClientLocation` SQL was read: three nullable columns, no backfill.
- Frontends: no request or response shape changes, so no handoff is needed.
