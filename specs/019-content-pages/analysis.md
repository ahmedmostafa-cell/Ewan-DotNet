# Analysis: S-019
| ID | Severity | Finding | Resolution |
|---|---|---|---|
| A1 | HIGH | Shared ids across types: a naive find would serve a terms block at `/about/{id}`. | FR-002 filters by type; US2 test. |
| A2 | HIGH | `slug` missing in the new schema. | FR-001 migration. |
| A3 | MEDIUM | Scenario ids differ between schemas. | FR-005/FR-006 captures. |
| A4 | MEDIUM | Per-type resource differences are easy to flatten. | FR-002 table; goldens per type. |
Coverage: FR-001 T001 · FR-002–FR-004 T002/T004 · FR-005 T005 · FR-006 T003.
