# Analysis: S-024
| ID | Severity | Finding | Resolution |
|---|---|---|---|
| A1 | HIGH | EF backfills `is_active` with false — would hide every existing feature. | Migration edited to default true; FR-001. |
| A2 | HIGH | Evaluator skipped missing wildcard tails (Laravel reports them required). | FR-006, unit tests, all replays. |
| A3 | MEDIUM | Goldens depended on seed names (Laravel "Storage" vs .NET "Material"). | Captures; exact paths limited to seed-independent fields. |
| A4 | LOW | `…/values` without values is a Laravel 500. | FE-7 fail body. |
