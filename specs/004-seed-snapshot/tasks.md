# Tasks: S-004
- [x] T001 Author `Seeds/full.sql` from the schema of record + analysis 05 enums/settings (FR-001)
- [x] T002 Validate the seed in strict mode against a disposable MySQL 8.0; fix every rejected value (reserved words, NOT NULL defaults) (SC-001)
- [x] T003 Overlays + `SeedLoader` + unit tests; recorder and replay use the loader (FR-002, SC-004)
- [x] T004 `SharedMySql` (single container, schema once, Respawn reset + seed) (FR-003)
- [x] T005 Move `SchemaDatabaseFixture` and `DotNetTarget` onto it; serialise DB classes (FR-004, SC-003)
- [x] T006 Record proof goldens with seed `full` from production Laravel: client login (S-026), countries (S-016) (FR-005, SC-002)
- [x] T007 Goldens always written with LF (recording on Windows produced CRLF-only diffs)
- [ ] T008 Gates, red demos, verification record, review, ship
