# Analysis: R-03

| ID | Severity | Finding | Resolution |
|---|---|---|---|
| A1 | HIGH | R-01 schema lacks `key` on labels/categories and names the permission translation `name` (Laravel resources: `key`, `title`). | T001 corrects it with a new migration (R-01 already merged — never edit its migration). |
| A2 | MEDIUM | Lookup by route pattern requires Phase P endpoints to use Laravel's exact URI templates incl. parameter names (`{country}`). | Plan states it; T003 fence checks catalog URIs equal manifest URIs; route ports already copy the manifest (route-table gate). |
| A3 | MEDIUM | `statistics` treated as staff-only — the dashboard home must load for every staff member. | Recorded in clarifications; listed in FE-1. |
| A4 | LOW | Laravel's web implication `create ← store` / `edit ← update` has no API route. | Not applicable to the API; omitted. |
| A5 | LOW | `HEAD` requests share the GET entry. | FR covered by T003 test. |

Coverage: FR-001 T002–T004 · FR-002 T005–T006 · FR-003 T007–T009 · FR-004 T001 · FR-005 T010–T011 · FR-006 T012 ·
SC-005 T013. No unmapped tasks.
