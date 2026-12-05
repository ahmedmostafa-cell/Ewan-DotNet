# Analysis: S-026
| ID | Severity | Finding | Resolution |
|---|---|---|---|
| A1 | HIGH | `devices.device_token` is unique here but not in Laravel: a second account logging in on the same phone would 500. | Decision 2 (row moves to the new account); integration test. |
| A2 | HIGH | The password regex contains `.{8,}`; splitting rule parameters on commas breaks it. | FR-001: `regex` keeps its parameter whole; red demo R3. |
| A3 | HIGH | `dev_message` is a number in register/login but a string in resend/edit_number — apps parse both. | FR-003/FR-004, golden exact paths; red demo R1. |
| A4 | MEDIUM | Users of both seeds differ; the old S-026 goldens target recorder-seed users. | New scenarios register their own accounts; the two legacy scenarios rewritten the same way and re-recorded. |
| A5 | MEDIUM | Laravel login writes locale NULL when absent; the column is non-null. | Decision 1. |
| A6 | MEDIUM | Cart has no provider column on the new schema. | Provider derived from the cart's items (clarification 3); tests for same/other/no provider. |
| A7 | LOW | `verify` exception path is `dd()`. | Unhandled → 500 JSON (D9), no special handling. |
