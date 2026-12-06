# Analysis: S-031
| ID | Severity | Finding | Resolution |
|---|---|---|---|
| A1 | HIGH | The superadmin role would be listed/editable through the role routes (Laravel has none). | Decision 1; integration; red demo R1. |
| A2 | HIGH | Duplicate back route names break the gate's one-permission-per-route mapping (unique index → DB error). | Decision 3 (validation); integration; red demo R4. |
| A3 | MEDIUM | Bulk store saves row by row; an undefined index is a 500 after earlier rows. | Per-row save; integration; red demo R3. |
| A4 | MEDIUM | Role delete always answers 422 with `"status":"success"`. | Ported; golden step. |
| A5 | MEDIUM | Permission delete with role links: the new pivot restricts. | Links deleted first; integration. |
| A6 | LOW | Envelope key orders differ per list (message/status). | Per-route printers; goldens. |
| A7 | LOW | Seeds differ (role names, permission sets). | Shape comparison; exact paths on created rows only. |
