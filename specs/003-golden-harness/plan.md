# Implementation Plan: Golden-Contract Harness (S-003)

**Branch**: `003-golden-harness` | **Spec**: [spec.md](spec.md)

## Clarifications (loop-answered, technical)
- Q: Compare raw body bytes or a canonical form? → A: **canonical form**: parse with `System.Text.Json` (`JsonNode`), apply rules, re-serialise both sides with one writer (relaxed escaping). Key order, raw number text, types and nulls survive; only string-escape style (`\u0627` vs literal) is ignored — JSON consumers cannot observe it. Laravel escapes non-ASCII by default, so byte comparison would fail on equal data.
- Q: Which headers are contract? → A: `Content-Type`, `X-RateLimit-Limit`, `X-RateLimit-Remaining`, `Retry-After`, `Location`; others (`Cache-Control`, `Date`, `Server`, cookies) are recorded for information but not compared. The list is a constant in the harness.
- Q: Where do capture/echo services come from? → A: `mendhak/http-https-echo` (pinned tag) on the recorder's Docker network with aliases for the three external hosts; captured requests are read from its JSON log.

## Structure
```text
tests/Ewan.Golden/                      # class library shared by recorder + replay (harness core)
  Model/ (Scenario, Step, Golden, StepResult, DbDiff, RedisDiff, SideEffect, Delta)
  Json/CanonicalJson.cs                  # parse + order-preserving re-serialise
  Normalisation/Normaliser.cs, Rules/(JwtRule, TimestampRule, NewIdRule, GeneratedFileNameRule), CorrelationMap.cs
  Database/TableSnapshot.cs, DbDiffer.cs # full snapshots keyed by PK
  Comparison/GoldenComparer.cs, DeltaRegistry.cs, ContractHeaders.cs
tools/Ewan.GoldenRecorder/              # console: docker orchestration (Testcontainers), Laravel image build, run, write goldens
tests/Ewan.ContractTests/
  Goldens/<story>/<route-id>/*.scenario.json|*.golden.json
  Seeds/*.sql                            # S-003: minimal seed; S-004: full snapshot
  deltas/*.json, active-stories.txt
  Replay/ReplayFixture.cs, Replay/GoldenReplayTests.cs
tests/Ewan.UnitTests/Golden/*            # harness self-tests (S003)
```
Golden/harness code lives under `tests/` and `tools/`, outside the production coverage gate; its own logic is covered by `Ewan.UnitTests` (FR-008) — gate scope extended to package `Ewan.Golden`.

## Verification of the recorder
`tools/Ewan.GoldenRecorder` needs Docker, network and a Laravel checkout, so it is outside the unit coverage gate. It is verified by its outputs: goldens recorded twice from the same seed are identical (SC-002), and they replay through the gated harness against .NET.

## Constitution Check
I/II PASS (this is the proof mechanism) · III PASS (DDL only in disposable containers) · IV PASS (no production code change except none) · V PASS (self-tests + gate scope) · VII PASS.
