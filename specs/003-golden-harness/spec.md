# Feature Specification: Golden-Contract Harness (S-003)

**Feature Branch**: `003-golden-harness` · **Created**: 2026-12-04 · **Status**: Draft
**Input**: Design §6.1 row 3 + D16 (owner choice A+C), D17, constitution II.

## Context
Every route story must prove that .NET answers exactly like Laravel. This story builds the machinery: record real Laravel behaviour (response, database changes, Redis changes, outgoing push/SMS) for scripted scenarios, store it as reviewable golden files, and replay the same scenarios against .NET with validating normalisation and a reviewed registry of intended differences.

**Ground-check (measured 2026-12-04)**
| Item | State |
|---|---|
| Schema of record + test fixture (S-002) | Exists (`SchemaDatabaseFixture`, per class) |
| Laravel production image recipe | Exists on `origin/release` (`Dockerfile`, nginx+php-fpm, `/health` in nginx) |
| Outgoing side effects | FCM v1 via curl to hard-coded `oauth2.googleapis.com` (TLS verified) and `fcm.googleapis.com` (`VERIFYPEER=false`); credentials from `FIREBASE_CREDENTIALS` (base64 service-account JSON); OurSMS via Guzzle, base URL `SMS_API_URL` (default `https://api.oursms.com/api-a/msgs`) |
| Golden harness / recorder / replay / deltas | Missing |
| .NET routes able to replay | `/health` only (business routes start at S-016) |
**Scope**: greenfield.

## User Scenarios & Testing
### US1 — Record Laravel's real behaviour as golden files (P1)
A developer writes a scenario (requests + inputs) and runs the recorder; it boots the exact production Laravel image against the schema of record and a seed, runs the scenario, and writes a golden file with, per request: status, contract headers, body, DB row changes, Redis changes and captured outgoing calls.
**AS1** Given a scenario, When recorded twice from the same seed, Then the two golden files are identical after normalisation. **AS2** Given a request that sends a push notification, When recorded, Then the push payload appears in the golden as a captured side effect, and nothing leaves the machine. **AS3** Given a request that writes rows, When recorded, Then the inserted/updated/deleted rows are in the golden keyed by table and primary key.

### US2 — Replay goldens against .NET (P1)
Contract tests replay every golden of every *active* story against .NET (same schema, same seed) and fail on any difference in status, contract headers, body (key order, types, number text, nulls), DB changes, Redis changes or side effects — except registered deltas.
**AS1** Given the `/health` golden recorded from Laravel's nginx, When replayed against .NET, Then it passes. **AS2** Given a body that differs only in a volatile value covered by a rule (JWT, timestamp, new id), When compared, Then it passes only if the value is valid for the rule (JWT decodes with expected claims; timestamp matches its format; ids correlate across body and DB). **AS3** Given a difference covered by a registered delta, When compared, Then it passes and the delta is reported; an unused delta fails the run (no stale deltas).

### US3 — Goldens are reviewable and owned (P2)
Each golden lives under its owning story and route; a story becomes *active* for replay when it is listed in `active-stories`; goldens for future stories are stored but not replayed (explicitly reported as pending, never silently skipped).

### Edge Cases
- Laravel's `json_encode` escapes non-ASCII as `\uXXXX`; comparison is on a canonical form (key order, raw number text, types, nulls preserved) so escaping style does not matter to consumers but everything else does.
- Normalisation may never change a JSON type, a money value, collection order, a host or a path.

## Requirements
- **FR-001** Scenario format (JSON) under `tests/Ewan.ContractTests/Goldens/<story>/<route-id>/<scenario>.scenario.json`: seed name, ordered steps (method, path, query, headers, JSON or form body incl. PHP bracket keys and `_method`, file parts), captures (`{{token}}` from a response path), normalisation rules per path.
- **FR-002** Golden format: `<scenario>.golden.json` next to it: per step — status, contract headers, canonical body, DB diff, Redis diff, side effects; plus recording metadata (Laravel commit, image digest, MySQL version, date).
- **FR-003** Recorder `tools/Ewan.GoldenRecorder`: builds the Laravel image from `git archive <ref>` of a given Laravel checkout with its own `Dockerfile`; starts network + MySQL 8.0 (schema of record + seed) + Redis 7 + HTTPS capture service aliased as `fcm.googleapis.com`, `oauth2.googleapis.com`, `api.oursms.com`; Laravel env: fixed `APP_URL`, `APP_KEY`, `JWT_SECRET`, `APP_DEBUG=false`, `CACHE_DRIVER=file` (current production), throw-away `FIREBASE_CREDENTIALS`, `SMS_API_URL` to the capture service; runs scenarios; writes goldens. Never contacts a real external service.
- **FR-004** DB diff: full-table snapshots of the 79 tables before/after each step; rows keyed by PK (keyless tables by full row); output added/removed/changed with column values.
- **FR-005** Normaliser: path-specific rules `jwt`, `timestamp:<format>`, `newId`, `generatedFileName`; correlation-preserving placeholders; rules validate before replacing; forbidden on numbers except `newId`.
- **FR-006** Delta registry `tests/Ewan.ContractTests/deltas/*.json`: {story, scenario, step, path, laravel, dotnet, reason, designRef}; unused deltas fail.
- **FR-007** Replay runner in `Ewan.ContractTests`: hosts the API (WebApplicationFactory) with Testcontainers MySQL/Redis loaded with the same schema + seed and the same config values (`APP_URL`-equivalent, JWT secret); replays active stories' goldens; compares; reports pending stories.
- **FR-008** Harness self-tests: unit tests for normaliser, differ, comparer, delta registry, canonicaliser with synthetic data (100% of harness logic).
- **FR-009** First goldens: `/health` (nginx) — replayed now; one recorded business GET (Laravel `GET /api/client/countries`-family lookup owned by S-016) stored as pending, proving the recorder end-to-end.

## Success Criteria
- **SC-001** `/health` golden replays green against .NET.
- **SC-002** A recorded business scenario is reproducible: two recordings normalise identically.
- **SC-003** A push-sending step's payload is captured (proved on a route that notifies, recorded as pending for its owner story) — or, if no notifying route can run on the minimal seed, the capture service is proved with a direct probe and the gap is carried to S-004 explicitly.
- **SC-004** Each normaliser rule and the delta registry are red-demonstrated (wrong JWT claim, wrong timestamp format, uncorrelated id, stale delta all fail).

## Assumptions
Recording is a developer-machine tool (needs Docker, network for the image build, and a Laravel checkout); CI replays committed goldens and needs neither Laravel nor PHP.
