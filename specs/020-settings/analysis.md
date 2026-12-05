# Analysis: S-020
| ID | Severity | Finding | Resolution |
|---|---|---|---|
| A1 | HIGH | `contacts.phone_code` missing. | FR-006 migration. |
| A2 | MEDIUM | Store response lists only pre-existing settings (Collection::fresh). | FR-005; behaviour test. |
| A3 | MEDIUM | Client vs provider contact rules differ (required vs nullable). | FR-003 per app. |
| A4 | LOW | `url`/`email` approximations. | Clarification 2; goldens. |
Coverage: FR-001…FR-006 → T001–T005.
