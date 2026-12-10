# Deep review: Z-01 (self-review, loop policy)

| # | Severity | Finding | Resolution |
|---|---|---|---|
| 1 | HIGH | Closing front-end rows as "handed off" without looking would hide work already done or still missing. | Every row checked against the current front-end code (three independent read-only passes), state recorded per row. |
| 2 | HIGH | The Tap secret keys are still in the released app (Q04-N1); a register row cannot fix that. | First item of FE-47; owner rotation step in the runbook; called out in the PR. |
| 3 | MEDIUM | F422 could not be fixed in the front end alone. | Backend filter + `country_id` (Z01 test, deltas). |
| 4 | MEDIUM | Permission loading in the admin portal (F300) would hide screens under the old keys (F401) and bounce users (F313/F302). | FE-47 groups the four to ship together. |
| 5 | LOW | F216 asked for variants the API never had for provider-owned products. | Laravel parity, recorded (decision 3). |
