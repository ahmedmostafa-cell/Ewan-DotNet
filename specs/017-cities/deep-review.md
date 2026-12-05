# Deep Review: S-017 Cities

> **SELF-REVIEW** (loop approach A). Same design as S-016 (Codex SIGN-OFF); new pieces: `exists`, conditional
> `required`, shared `PhpInput` helpers.

## A. Verdict
**PASS** — findings fixed on the branch.

## B. Findings
Issue 1: [HIGH] Red demo C1 (lists oldest first) stayed green: shape goldens cannot compare order and no behaviour test
asserted it — **fixed**: app-list test asserts `latest()` order (ties by id).
Issue 2: [HIGH] Laravel's full seed uses `shipping_on = distance`, ours `city`; the conditional `shipping_price` golden
would have compared different branches — **fixed**: the validation scenario runs on `full+shipping-city`, which the
replay target now supports.
Issue 3: [HIGH] (found while starting S-017, fixed in S-016's PR) SimpleCityResource `slug` must be `null`; shape mode
had accepted a non-null value. S-017 pins `data[*].slug` and `data[*].city.slug` exactly.
Issue 4: [MEDIUM] CI's secret scan refused the committed fixture token — **fixed** in S-016's PR with the `{{jwt:<id>}}`
macro (minted at run time from the recording secret).
Issue 5: [MEDIUM] My test expected `area: []` to be ignored; Laravel rejects it (`min:4` applies to an empty array) —
test corrected; the unreachable empty-area branch removed.
Issue 6: [LOW] District `short_name`/`postal_code` print `null` (no columns yet) — forwarded to S-018, noted in FE-4.

## C. Coverage validation
✓ spec FR-001…FR-005 · ✓ tasks T001–T006

## F. Risks
In-use delete refusal (FE-4). Shape goldens cannot see ordering — order is covered by behaviour tests.

## IMPLEMENTATION FIX TASK
Story: S-017
Fix the following issues: (none — all findings fixed on the branch)
