# Analysis: S-017
| ID | Severity | Finding | Resolution |
|---|---|---|---|
| A1 | HIGH | Shape mode lets null match any value — S-016 shipped a non-null city `slug` unnoticed. | FR-005 pins `data[*].slug`; S-016 fixed in its PR. |
| A2 | MEDIUM | New `District` lacks `short_name`/`postal_code`. | Forwarded to S-018 (clarification 2). |
| A3 | MEDIUM | `postal_code` `min:4` is numeric (value ≥ 4), not length. | Evaluator already sizes numerics under `numeric`. |
| A4 | LOW | Keyword `LIKE` without escaping. | Parity. |
Coverage: FR-001 T002/T003 · FR-002 T001 · FR-003/4 T002/T004 · FR-005 T005 · US5 T004.
