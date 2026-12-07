# Analysis: S-039
| ID | Severity | Finding | Resolution |
|---|---|---|---|
| A1 | HIGH | Product search returns inactive and unverified products whose description matches. | Decision 6; red R6. |
| A2 | HIGH | A guest without token reads and clears the providers' search history. | Decision 7; red R7. |
| A3 | HIGH | Store details and the product page answer 500 for variants without features. | Decision 1; red R1. |
| A4 | MEDIUM | Feature filters never match dashboard-created variants (numeric ids). | Decision 4; red R4. |
| A5 | MEDIUM | The filter's features always print nulls. | Decision 2; red R2. |
| A6 | LOW | Unknown `provider_id` and category-less products answer 500. | Decisions 3, 9. |
| A7 | LOW | Sort order depended on MySQL's non-deterministic grouped row. | Decision 5 (first variant). |
| A8 | LOW | Golden cannot upload files (slider/review images). | Integration tests assert image URLs. |
