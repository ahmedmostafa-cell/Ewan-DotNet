# Analysis: S-038
| ID | Severity | Finding | Resolution |
|---|---|---|---|
| A1 | CRITICAL | Verification routes need only a token: a provider can approve their own products. | Decision 1; red R1. |
| A2 | HIGH | The show prints the provider's `reset_code` and `verified_code`. | Decision 3; red R2. |
| A3 | HIGH | A revision that changes categories makes the show answer 500 (`pluck('name')`). | Decision 4. |
| A4 | MEDIUM | Image changes are never shown; every size guide shows as changed. | Decision 4; red R4, R5. |
| A5 | MEDIUM | Raw arrays name columns the new schema dropped. | Decision 2 (Laravel defaults / never-written values). |
| A6 | LOW | The push title is null for providers whose locale is neither ar nor en. | Decision 6. |
| A7 | LOW | Golden scenarios cannot upload files, so media shapes are covered by integration tests only. | Tests assert the media keys and values. |
