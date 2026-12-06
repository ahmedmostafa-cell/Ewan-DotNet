# Analysis: S-034
| ID | Severity | Finding | Resolution |
|---|---|---|---|
| A1 | HIGH | `provider_listings` lacks `is_active`/`ordering`; EF would backfill FALSE. | Migration with default TRUE (SQL read). |
| A2 | HIGH | Colour+size catalogue always 500 in Laravel. | Decision 2; integration; red R3; FE-10. |
| A3 | HIGH | Deleting listed variants would erase ratings / hit RESTRICT order lines. | Decision 3; integration; red R1. |
| A4 | MEDIUM | Image delete unscoped. | Decision 4; red R2. |
| A5 | MEDIUM | A variant-less priced row cannot exist in the new schema. | Decision 1. |
| A6 | MEDIUM | One-table provider categories: the main category must be a root. | First root row; red R5. |
| A7 | MEDIUM | Dashboard provider CRUD is a separate concern. | Decision 5 (→ S-036). |
| A8 | LOW | Search's `orWhere` widens the whole query. | Ported as is; red R4. |
| A9 | LOW | `popular` and catalogue data are seed-dependent. | Not exact paths; shape compare. |
