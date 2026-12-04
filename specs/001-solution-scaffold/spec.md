# Feature Specification: Solution Scaffold (S-001)

**Feature Branch**: `001-solution-scaffold`
**Created**: 2026-12-04
**Status**: Draft
**Input**: Story S-001 of the approved master design `docs/superpowers/specs/2026-12-04-ewan-dotnet-backend-design.md` (§6.1 row 1; decisions D5, D6, D7, D8, D17, D18, D19, D22, D23, D24, D28).

## Context

Ewan's Laravel backend is being rewritten in .NET with zero change to its consumers. S-001 is the first story: it creates the empty, correctly-structured solution every later story builds into, the quality gates every later story must pass, and the evidence for one open technical choice (which MySQL data-access provider can honour Laravel's database session behaviour). It ships **no business route**.

**Ground-check (2026-12-04)**: the repository holds only documentation and pipeline configuration (commits `fff181c`, `f588a68`, `a8d2ddd`): design, analysis, manifest, constitution, `.speckit/project.yml`, `docs/STORY-LOOP.md`, `CLAUDE.md`. No solution, project, test, container or CI file exists. Toolchain present: SDK 10.0.401, Docker 28.3.0. **Scope: greenfield** for code; the pipeline configuration is reused as-is (extend-only).

## Clarifications

### Session 2026-12-04

Answered by the loop under `docs/STORY-LOOP.md` §1 (technical, not owner-class):

- Q: Which assertion library — FluentAssertions went commercial from v8 (same pattern as MediatR/AutoMapper, D22)? → A: **AwesomeAssertions** (Apache-2.0 community continuation of FluentAssertions 7, API-compatible), pinned centrally; FluentAssertions ≥ 8 is forbidden like MediatR/AutoMapper. Reason: keeps the familiar fluent style with no licence exposure.
- Q: xUnit v2 or v3? → A: **xUnit v3** (current major; native `Assert.Skip` is NOT used for Docker-absent cases — FR-019 requires an explicit failure). Reason: v2 is in maintenance; starting a new suite on it buys a migration later.
- Q: How is the architecture fence implemented — a third-party architecture-test library or a home-grown check? → A: **Home-grown check** in `Ewan.UnitTests` that reads the production `.csproj` files' `ProjectReference` items and the compiled assemblies' references, compared against the FR-002 allow-list. Reason: zero extra dependency, checks both declared and actual references, and also catches unlisted projects (FR-003).

## User Scenarios & Testing *(mandatory)*

Actors: the **implementing agent/developer** (writes later stories), the **reviewer** (deep-review), the **operator** (builds and runs the service).

### User Story 1 — A developer can build and test a correctly layered solution (Priority: P1)

A developer clones the repository, runs one build command and one test command, and both succeed with zero warnings. The solution already contains every project the design names, wired so that a forbidden dependency between layers fails the build or a test.

**Why this priority**: every one of the following 55 stories writes into this structure; a wrong layering decision here is paid 55 times.

**Independent Test**: fresh clone → build → test; then deliberately add a forbidden reference (e.g. Domain referencing Infrastructure) and observe the architecture check fail.

**Acceptance Scenarios**:

1. **Given** a fresh clone with the pinned SDK, **When** the full non-incremental build runs, **Then** it succeeds with 0 warnings and 0 errors.
2. **Given** the built solution, **When** the test command runs, **Then** all tests pass, including the architecture checks.
3. **Given** a change that makes an inner layer depend on an outer layer, **When** tests run, **Then** the architecture check fails naming the offending dependency.
4. **Given** a package added with an explicit version inside a project file, **When** the build runs, **Then** it fails because versions are centrally managed.

---

### User Story 2 — The service starts and reports healthy (Priority: P1)

An operator starts the API service (directly or as a container) and the health endpoint answers exactly as Laravel's production health endpoint does today (`GET /health` → HTTP 200, body `ok`). No other route answers yet.

**Why this priority**: Railway's health check and the later gateway depend on it; it is also the project's smoke test (`.speckit/project.yml`).

**Independent Test**: start the service; request `/health`; request any other path.

**Acceptance Scenarios**:

1. **Given** the API is running, **When** `GET /health` is requested, **Then** the response is 200 with body exactly `ok` (text/plain).
2. **Given** the API is running, **When** any other path is requested, **Then** it is not served by a business handler (404); the exact Laravel-compatible 404 body is S-008's scope.
3. **Given** the container image, **When** it starts with configuration supplied only through environment variables, **Then** it runs as a non-root user and reports healthy.
4. **Given** the local compose stack (API + MySQL 8.0 + Redis 7), **When** it is brought up, **Then** all three reach a healthy/running state with no credential stored in a committed file.

---

### User Story 3 — The data-access provider choice is decided by evidence (Priority: P1)

The reviewer can read a recorded comparison of the candidate MySQL providers, run the spike tests, and see that the chosen provider works with the pinned data framework version and can reproduce Laravel's database session behaviour on every connection.

**Why this priority**: S-002 maps 79 tables on top of this choice; D28's session contract is what keeps .NET's reads and writes identical to Laravel's on the shared database.

**Independent Test**: run the spike test class against a disposable MySQL 8.0 container.

**Acceptance Scenarios**:

1. **Given** a disposable MySQL 8.0 instance, **When** the spike opens a connection through the chosen provider, **Then** the session reports character set `utf8` (utf8mb3) with collation `utf8_unicode_ci` and `sql_mode` exactly `NO_ENGINE_SUBSTITUTION`.
2. **Given** connection pooling is enabled, **When** a connection is returned to the pool, its session is altered, and it is reused, **Then** the session state is re-applied (the reused connection again reports the contract values).
3. **Given** a row containing a zero date (`0000-00-00 00:00:00`) written under the relaxed SQL mode, **When** it is read through the provider, **Then** the read does not throw and yields a defined "no date" value.
4. **Given** the provider, **When** a minimal mapped entity is queried with the data framework at the pinned version, **Then** the query succeeds.
5. **Given** both candidates were evaluated, **When** the reviewer opens `research.md`, **Then** it records versions, each criterion's pass/fail per candidate with evidence, the choice and the rejected alternative's reason.

---

### User Story 4 — Every change is gated automatically (Priority: P2)

On every push and pull request, continuous integration builds without incremental shortcuts, runs the tests (including the container-based ones), enforces formatting, and enforces the coverage gate.

**Why this priority**: the loop runs unattended; gates must exist before the first feature story.

**Independent Test**: open a PR that breaks formatting / drops coverage / breaks a test and observe CI fail; a clean PR passes.

**Acceptance Scenarios**:

1. **Given** a pull request, **When** CI runs, **Then** it executes build (non-incremental), tests, formatting verification and the coverage gate, and reports each as a separate failing/passing step.
2. **Given** code in the gated scope (Domain, Application, API Compat) that is not fully covered, **When** CI runs, **Then** the coverage gate fails.
3. **Given** the scaffold as delivered, **When** CI runs, **Then** all gates pass.

---

### Edge Cases

- Gated scope contains no executable code yet → the coverage gate must not fail spuriously on an empty scope, but must fail as soon as uncovered code appears in it (proven by a temporary uncovered member in a red-first demo).
- Docker is unavailable on the machine → container-based tests fail clearly with a message naming the prerequisite (they are not silently skipped).
- The pinned SDK is missing → the build fails with the SDK-resolution error, not with a later obscure error.
- A developer adds a project outside the defined set → the architecture check fails until the project is classified into a layer.

## Requirements *(mandatory)*

### Functional Requirements

**Solution & layering**
- **FR-001**: The solution MUST contain exactly these projects: `src/Ewan.Domain`, `src/Ewan.Application`, `src/Ewan.Infrastructure`, `src/Ewan.API`, `src/Ewan.Gateway`, `tests/Ewan.UnitTests`, `tests/Ewan.IntegrationTests`, `tests/Ewan.ContractTests` (D6, design §5.2).
- **FR-002**: Allowed project references MUST be: Domain → none; Application → Domain; Infrastructure → Application (and transitively Domain); API → Application + Infrastructure; Gateway → none of the above. Test projects may reference any production project.
- **FR-003**: An automated architecture check MUST fail when FR-002 is violated, or when a production project not listed in FR-001 exists.
- **FR-004**: Each production layer MUST expose a single service-registration entry point (AddDomain / AddApplication / AddInfrastructure / AddApi) and the API host MUST compose them.
- **FR-005**: The SDK version MUST be pinned to .NET 10 (feature band 10.0.4xx, roll-forward within the band) (D5).
- **FR-006**: Shared build settings MUST enable nullable reference types, treat warnings as errors, and enable the platform code analyzers; package versions MUST be centrally managed and a project-level version MUST fail the build.
- **FR-007**: The central package list MUST pin the packages the design fixes: source-generated Mediator (D22), FluentValidation, EF Core 10, the chosen MySQL provider (FR-016), Dapper (D24), YARP (D1), StackExchange.Redis (D11/D26), xUnit v3, AwesomeAssertions, Moq, Testcontainers for MySQL and Redis, Respawn (D17), coverlet. AutoMapper, MediatR and FluentAssertions ≥ 8 MUST NOT be present (D22; Clarifications), enforced by a fence test over the central package list.

**Hosts**
- **FR-008**: The API host MUST answer `GET /health` with HTTP 200, content type `text/plain`, body exactly `ok` (D8; matches Laravel's nginx health response) and MUST register no other endpoint.
- **FR-009**: The Gateway host MUST start with a YARP proxy configured with zero routes and zero clusters; route configuration is S-013's scope.
- **FR-010**: Configuration MUST come from appsettings files without secrets plus environment variables / user-secrets; no committed file may contain a password, connection-string credential, token or key (D19). A test MUST scan committed configuration files for credential patterns.

**Containers**
- **FR-011**: A multi-stage container build for the API MUST produce an image that runs as a non-root user and listens on the port given by the `PORT` environment variable (Railway convention, default 8080).
- **FR-012**: A local compose file MUST start the API, MySQL 8.0 (with `mysql_native_password`, as the Laravel compose) and Redis 7, with credentials supplied via environment variables (an example env file without real values may be committed).

**Provider spike (D7, D28)**
- **FR-013**: Integration tests MUST evaluate both candidates (`Microting.EntityFrameworkCore.MySql`, `MySql.EntityFrameworkCore`) against a disposable MySQL 8.0 container on: (a) compatibility with the pinned EF Core 10; (b) applying the session statements `SET NAMES utf8 COLLATE utf8_unicode_ci` and `SET SESSION sql_mode='NO_ENGINE_SUBSTITUTION'` on every connection open, including pooled reuse; (c) reading a zero date without throwing; (d) a minimal mapped query.
- **FR-014**: The session application mechanism MUST be a single reusable component (one declaration) placed in Infrastructure, used by the spike and later by S-002's connection factory.
- **FR-015**: A candidate that fails any of FR-013 (a)–(d) MUST NOT be chosen; if both fail a criterion, the story MUST stop and escalate (design D7).
- **FR-016**: The chosen provider and the full evidence MUST be recorded in `specs/001-solution-scaffold/research.md`; the rejected candidate's spike code MUST be removed after the decision, with its results kept in research.md.

**Gates**
- **FR-017**: A continuous-integration workflow MUST run on push and pull request: restore, non-incremental build, tests (with Docker available), formatting verification, coverage gate.
- **FR-018**: The coverage gate MUST require 100% line and 100% branch coverage on `Ewan.Domain`, `Ewan.Application` and the `Ewan.API` Compat namespace (D17), and MUST fail when uncovered code exists in that scope.
- **FR-019**: Container-based tests MUST fail with an explicit message when Docker is unavailable, never skip silently.

### Key Entities

- **Spike probe entity**: a minimal table/entity used only by the provider spike (created inside the disposable container, never in the Ewan database).
- **DB session contract**: the set of session statements Laravel applies (charset/collation, SQL mode); declared once and reused.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A fresh clone builds with 0 warnings and 0 errors and all tests pass on the first attempt (measured on the developer machine and in CI).
- **SC-002**: 100% of the forbidden layer dependencies in FR-002 are detected by the architecture check (each demonstrated red in a red-first demo).
- **SC-003**: The health check answers correctly in 100% of 3 consecutive cold starts (process and container).
- **SC-004**: The provider decision is backed by a pass/fail result for 4 criteria × 2 candidates (8 recorded results) in research.md.
- **SC-005**: Every CI gate (build, test, format, coverage) is shown failing at least once on a deliberate violation and passing on the delivered code.
- **SC-006**: Zero credentials in committed files (secret-scan test green; red-demonstrated with a planted fake credential).

## Assumptions

- MySQL 8.0 is the provisional server version (Laravel `docker-compose.yml`); production qualification happens in S-015 (design D4).
- The default .NET SDK on the machine and CI runner (10.0.4xx) is acceptable; the exact patch is pinned with roll-forward within the feature band.
- GitHub Actions is the CI provider (the repository is on GitHub); the CI runner's Docker is used for Testcontainers.
- The coverage tool's empty-scope behaviour is handled by the gate script (edge case); the exact mechanism is the plan's decision.
- The `new-origin` organisation remote does not exist yet; shipping targets `origin` only (`.speckit/project.yml`).

## Out of Scope

Any business route; the Compat layer's behaviour (S-006…S-008); schema mapping and the production connection factory (S-002 — S-001 only provides the reusable session component and the spike); the golden harness (S-003); gateway routing and readiness (S-013); Laravel-side changes.
