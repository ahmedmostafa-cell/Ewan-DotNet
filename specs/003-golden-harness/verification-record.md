# Verification Record — S-003 Golden-Contract Harness

Date 2026-12-04 · Branch `003-golden-harness` · Docker 28.3.0 · Laravel `origin/release@9be73a5`.

## Recording (production Laravel image built from `git archive origin/release` with its own Dockerfile)
| Scenario | Story | Laravel status | Replay |
|---|---|---|---|
| `get-health` | S-003 | 200 (`text` "ok"; Content-Type `application/octet-stream, text/plain` — nginx double header) | **green** against .NET with registered delta `deltas/S-003.json` |
| `list-ar`, `list-en` (`GET /api/client/countries`) | S-016 | 200 (JSON, `X-RateLimit-Limit 60`, `Remaining 59`, flag URL `http://ewan.test/dashboardAssets/images/cover/cover_sm.png`) | pending (owner S-016), reported by the replay suite |

**SC-002 reproducibility**: second full recording run → `git diff` on the three goldens: no content change.

## Gates
| Gate | Result |
|---|---|
| build `--no-incremental` | 0 warnings, 0 errors |
| full suite | **140/140** |
| coverage gate (now including package `Ewan.Golden`) | PASS — 105 classes at 100% line+branch |
| format | clean |

The first gate run with the harness in scope failed (DeltaRegistry, GoldenComparer, DatabaseSnapshot, RedisSnapshot, ScenarioRunner, JwtValidator, Normaliser, SideEffect, RecordingEnvironment below 100%); closed with targeted edge tests (keyless rows with NULLs, Redis non-string keys, captures end-to-end, partial delta matches, object-instead-of-value rules) and by removing dead `Redis is null` branches (both targets always have Redis).

## Red-first demonstrations (`evidence/red/`)
RD-1 .NET `/health` body `OK` → replay RED · RD-2 stale delta → RED · RD-3 delta for a missing scenario → RED · RD-4 JWT masked without validation → 7 tests RED (first attempt failed at *build* — unused parameter — and was redone so the tests fail) · RD-5 timestamp format unchecked → RED · RD-6 uncorrelated new id accepted → RED.

## Findings / carried items
1. **Laravel `/health` sends two Content-Type values** — S-001's contract note corrected; delta registered.
2. **SC-003 (push/SMS capture proven inside a recording) carried to S-012**, which owns side-effect services and needs the S-004 seed for a notifying route. The capture service itself (`mendhak/http-https-echo:37`) was probed manually (HTTPS POST captured with path and body).
3. Laravel's rate-limit headers appear on API routes (`60` / `59` after a cache clear) — the replay will require them from S-008/S-010 onward.
