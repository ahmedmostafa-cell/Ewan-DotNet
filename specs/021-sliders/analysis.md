# Analysis: S-021
| ID | Severity | Finding | Resolution |
|---|---|---|---|
| A1 | HIGH | `slug` missing in the new schema while index searches it and the resource prints it. | FR-001 migration. |
| A2 | HIGH | V2 provider sliders crash Laravel (500). | D2: check skipped without ids; branch row + test. |
| A3 | MEDIUM | V2 update silently uses store rules (`{id}` route param). | D1 kept; golden step 11 + test. |
| A4 | MEDIUM | `product_ids` printed as sent (strings vs numbers). | FR-003 PHP json_encode; golden step 8 + test. |
| A5 | MEDIUM | Uploads are not expressible in scenarios. | D7 integration tests. |
| A6 | LOW | Laravel's seed renders product 1 with a 500 in `SimpleProductResource`; scenario uses product 2. | Recorded data choice, no delta. |
Coverage: FR-001 T002 · FR-002 T003/T004/T005 · FR-003 T003/T005 · FR-004 T005 · FR-005 T001/T006.
