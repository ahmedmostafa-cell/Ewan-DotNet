# Analysis: S-041
| ID | Severity | Finding | Resolution |
|---|---|---|---|
| A1 | HIGH | Laravel answers 500 for a missing or emptied cart (GET, last-line delete, clear). | Decision 1; red R1; golden leaves those steps out. |
| A2 | HIGH | Any cart line can be deleted by id (IDOR). | Decision 2; red R2. |
| A3 | MEDIUM | Shipping under-counts providers (guest and reorder lines). | Decision 3; red R3. |
| A4 | MEDIUM | The coupon preview ignores activity, dates and usage. | Kept (decision 4); checkout validates (S-04x). |
| A5 | LOW | Non-numeric quantities: string comparison / TypeError. | Decision 5. |
| A6 | LOW | `update_count`'s variant lookup and `reorder`'s findOrFail cannot miss (restrict FKs). | No branch kept; commented. |
| A7 | LOW | Settings differ between the Laravel and .NET seeds. | Golden pins quantities/totals of lines only; tests set settings and restore them. |
