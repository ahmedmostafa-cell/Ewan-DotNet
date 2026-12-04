# Tasks: Golden-Contract Harness (S-003)
Tests required; `[Trait("Category","S003")]`.

- [x] T001 Create `tests/Ewan.Golden` (classlib) + `tools/Ewan.GoldenRecorder` (console); add to sln; central package for the echo image constant only (no new NuGet beyond Testcontainers, MySqlConnector, StackExchange.Redis)
- [x] T002 [P] Models + `CanonicalJson` (FR-001, FR-002)
- [x] T003 [P] `Normaliser` + 4 rules + `CorrelationMap` (FR-005)
- [x] T004 [P] `TableSnapshot` + `DbDiffer` (FR-004); Redis key snapshot/diff
- [x] T005 [P] `GoldenComparer`, `ContractHeaders`, `DeltaRegistry` (FR-006)
- [x] T006 Unit self-tests for T002–T005 in `tests/Ewan.UnitTests/Golden/` (FR-008); extend coverage gate scope to package `Ewan.Golden`
- [x] T007 Recorder: Laravel image build from `git archive`, network, MySQL+seed, Redis, capture service, env, scenario runner, golden writer (FR-003)
- [x] T008 Minimal seed `tests/Ewan.ContractTests/Seeds/minimal.sql`
- [x] T009 Replay fixture + runner + `active-stories.txt` + pending report (FR-007)
- [x] T010 Goldens: S-003 `/health`; pending S-016 countries lookup; capture probe (FR-009, SC-001..SC-003)
- [x] T011 Red demos: JWT claim wrong, timestamp format wrong, uncorrelated id, stale delta, body key reorder (SC-004)
- [x] T012 Gates + verification record
