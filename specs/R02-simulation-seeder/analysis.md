# Analysis: R-02

| ID | Severity | Finding | Resolution |
|---|---|---|---|
| A1 | MEDIUM | FR-003 determinism depends on AUTO_INCREMENT starting at 1; `seed` on a non-empty DB would shift ids. | FR-002 already refuses `seed` on a DB with users; `reset` recreates the DB. No change. |
| A2 | MEDIUM | Plan said "replace the TimestampInterceptor"; FR-003 needs fixed timestamps but the interceptor stamps `now`. | Plan clarified: the seeder context uses a seeded clock (`TimestampInterceptor` with a stepping clock) — same interceptor, deterministic time. |
| A3 | LOW | `OrderMath` is declared in Seeding but Phase P checkout will need the same rules (house rule "one declaration"). | Place it in `Ewan.Application/Orders/OrderMath.cs` (pure logic, 100% coverage gate) instead of Infrastructure; tasks T002/T004 updated. |
| A4 | LOW | FR-008 (speed) has no test. | Covered by T006 (asserts small seed < 60 s). |

Coverage: FR-001 T001/T010 · FR-002 T003/T005/T010 · FR-003 T008 · FR-004–007 T006/T007 · FR-008 T006 · SC-004 T011.
