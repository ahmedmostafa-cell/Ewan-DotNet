# Analysis: S-016

| ID | Severity | Finding | Resolution |
|---|---|---|---|
| A1 | HIGH | Route-table gate marks a story delivered only when ALL its routes are served → the 9 routes ship together. | One branch; tasks phase the work, one PR. |
| A2 | HIGH | Seeder phone codes `+966` differ from Laravel's stored `966`; apps display/compare `phone_code`. | FR-010 fixes the seeder (R-02 data bug). |
| A3 | MEDIUM | Dashboard goldens need a token before dashboard login is ported. | Clarification 4: fixed superadmin token for user 1. |
| A4 | MEDIUM | Coverage gate (100%) applies to Application → every rule branch needs a unit test. | T002 written first. |
| A5 | MEDIUM | `created_at` timezone: new schema stores UTC, Laravel printed Riyadh dates. | Plan: convert via `LaravelDates`. |
| A6 | LOW | Laravel's `provider` table phone-code cascade has no new-schema twin (providers are users). | FR-007 covers users only. |

Coverage: FR-001…FR-004 T005–T006 · FR-005 T002–T003 · FR-006/7 T007 · FR-008 T008 · FR-009 T010 · FR-010 T004 ·
US5 T011 · FE T012 · gates T013.
