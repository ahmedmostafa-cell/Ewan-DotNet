# Analysis: S-040
| ID | Severity | Finding | Resolution |
|---|---|---|---|
| A1 | HIGH | The first draft validated the body id; Laravel validates and toggles the route id. | Golden recorded first; decision 1; red R4. |
| A2 | MEDIUM | Token-less guest rows must never be listed (a guest with no token sees none). | Decision 2; red R1. |
| A3 | MEDIUM | A user's list and toggle must not include guest-token rows. | Decision 3; red R2. |
| A4 | LOW | The golden first captured ids from category 4, absent from the .NET seed. | Both products in category 2, captured from one list. |
