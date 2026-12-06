# Analysis: S-032
| ID | Severity | Finding | Resolution |
|---|---|---|---|
| A1 | HIGH | Laravel's cascade would wipe categories, permissions and role grants; the new schema restricts (500). | Decision 1 (422 refusal), FE-9; integration; red R1/R2. |
| A2 | MEDIUM | `validated()` writes only sent keys. | `Has()` guards; integration; red R3. |
| A3 | LOW | The not-paginated category list prints the label NAME; the others nest the label resource. | Two printers; goldens. |
| A4 | LOW | New rows need a side bar position. | Decision 2. |
