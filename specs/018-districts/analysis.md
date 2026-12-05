# Analysis: S-018
| ID | Severity | Finding | Resolution |
|---|---|---|---|
| A1 | HIGH | Schema lacks three Laravel fields shown by the dashboard. | FR-001 migration (additive). |
| A2 | MEDIUM | Laravel update-validation bug would be copied by a verbatim port. | FR-003 fix + delta + FE-5. |
| A3 | MEDIUM | S-017's district list prints null short_name/postal_code. | After FR-001 it prints the stored values (Laravel parity restored). |
| A4 | LOW | Order not visible to shape goldens. | Behaviour test asserts `latest()` order. |
Coverage: FR-001 T001 · FR-002–FR-005 T002/T003 · FR-006 T004 · US5 T003.
