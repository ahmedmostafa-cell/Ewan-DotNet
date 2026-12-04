# 01 — Senux Methodology: what to replicate for the Ewan .NET rebuild

**Date:** 2026-12-04
**Source studied:** `D:\senux` (the .NET backend, about 2,050 commits, specs 001–299, delivered May–Nov 2026), plus the user-level skills in `C:\Users\user\.claude\skills\{speckit-run,deep-review,speckit-fix,story-loop,qc-test-plan}` and `C:\Users\user\.agents\skills\qc-playwright-runner`.
**Purpose:** Describe how Senux was built and run so the Ewan backend (now Laravel 8 at `D:\Ewan-Laravel\Ewan-Laravel`) can be rebuilt in .NET with the same method.
**Status:** Analysis only. Nothing in `D:\senux` or in the Ewan code was modified. Secrets seen in Senux are not reproduced here.

> **Reading guide.** Each part has a distinct job:
> - §1: the technical blueprint (what the code looks like).
> - §2: the delivery pipeline (how stories flow, what each skill needs).
> - §3: the shape of the design doc that feeds the loop.
> - §4: the Ewan checklist.
> - §5: lessons that cost Senux real time.
>
> Where Senux *documents* one thing and the code does another, both are recorded. The code wins.

---

## 1. Senux architecture blueprint

### 1.1 Stack and solution layout

| Item | Senux value |
|---|---|
| SDK | .NET 9 (`global.json`: `9.0.203`, `rollForward: latestFeature`) |
| Projects | All `net9.0`, `Nullable` + `ImplicitUsings` on |
| DB | PostgreSQL 16, Npgsql EF Core 9.0.0 |
| Pattern | Clean Architecture + "Lean CQRS" (MediatR), no service layer *by doctrine* |
| Frontend | Angular 21 + PrimeNG (separate repo) |
| Root files | `Senux.sln`, `Directory.Build.props` (only `RestoreIgnoreFailedSources`), `NuGet.config` (nuget.org only), `Dockerfile`, `docker-compose.yml`, `docker-compose.db.yml`, `docker-compose.override.yml` |

```
Senux.sln
src/
  Senux.Domain          (no project refs)          Entities/{Module}, Enums, Common/BaseEntity, Interfaces/ (repo + UoW contracts)
  Senux.Application  →  Domain                     Features/{Module}/{Feature}/{Commands,Queries,Models}, Common/*
  Senux.Infrastructure → Domain, Application       Persistence/{AppDbContext, Configurations/{Module}, Migrations, Conventions}, Repositories, Services
  Senux.API          →  Domain, Application, Infra Controllers/{Module}, Authorization/, Middleware/, Program.cs
tests/
  Senux.Tests        →  API                         Unit/{Module}/..., Integration/{Module}/..., Support/
tools/                                              one-off console apps + qc_run_status.py
docs/                                               see §2.9
specs/NNN-slug/                                     Spec Kit artifacts per story
```

Size at the end: Domain 227 files, Application about 2,215 (about 650 handlers, about 393 validators), Infrastructure about 503 (about 168 migrations), API 125 (108 controllers), Tests about 1,277 files with about 8,500 test methods.

**Modules** are both feature-folder names and DB table prefixes: `SC` (system/permissions), `GA` (accounting), `HIS` (outpatient), `IP` (inventory), `AD` (admin), `MED` (clinical). Tables are snake_case with the module prefix (`his_specialties`, `sc_users`). Columns are left PascalCase, which forces quoting in raw SQL; avoid this in Ewan.

### 1.2 Packages (versions as shipped)

| Project | Packages |
|---|---|
| Domain | Microsoft.Extensions.Identity.Stores 9.0.0 (because `AppUser : IdentityUser<Guid>` lives in Domain) |
| Application | MediatR 12.4.0 · FluentValidation 11.9.0 + DependencyInjectionExtensions 11.9.0 · Microsoft.EntityFrameworkCore 9.0.0 (handlers call `ToListAsync` on `IQueryable`) · ExcelDataReader 3.9.0 · System.Text.Encoding.CodePages 9.0.0 · Microsoft.Extensions.Hosting.Abstractions 9.0.0 |
| Infrastructure | Npgsql.EntityFrameworkCore.PostgreSQL 9.0.0 · Microsoft.AspNetCore.Identity.EntityFrameworkCore 9.0.0 · Microsoft.EntityFrameworkCore.Design 9.0.0 · Microsoft.AspNetCore.Authentication.JwtBearer 9.0.0 · System.IdentityModel.Tokens.Jwt 8.0.1 · Microsoft.IdentityModel.Tokens 8.0.1 · QRCoder 1.6.0 |
| API | Swashbuckle.AspNetCore 6.6.2 · EF Core Design 9.0.0 |
| Tests | xunit 2.9.0 · xunit.runner.visualstudio 2.8.2 · Microsoft.NET.Test.Sdk 17.11.0 · Moq 4.20.70 · MockQueryable.Moq 7.0.3 · Microsoft.AspNetCore.Mvc.Testing 9.0.0 · coverlet.collector 6.0.2 · Testcontainers.PostgreSql 3.9.0 (**referenced, never used**) |

**Not used:** Serilog, FluentAssertions, NSubstitute, Bogus, Respawn, NetArchTest, AutoMapper/Mapster, API versioning, the HealthChecks packages, rate limiting, ProblemDetails, resx localization, central package management.

### 1.3 Request flow and layering

```
HTTP → Controller (thin: [Authorize] + [AuthorizePermission("X.Y.Z")], mediator.Send, return StatusCode(r.StatusCode, r))
     → MediatR pipeline: ValidationBehavior<,> (the ONLY behavior; the design doc's LoggingBehavior never shipped)
     → Handler (business logic + refusals, returns ApiResponse<T>)
     → IQueryRepository<T>.Query() (AsNoTracking) / IUnitOfWork.{Set}.AddAsync/UpdateAsync/DeleteAsync
     → AppDbContext (single context, IdentityDbContext<AppUser,AppRole,Guid>) → PostgreSQL
```

- **Feature folders, one folder per use case**, three files each: `Features/HIS/Specialties/Commands/CreateSpecialty/{CreateSpecialtyCommand, CreateSpecialtyCommandHandler, CreateSpecialtyCommandValidator}.cs`, `Queries/GetSpecialties/...`, `Models/SpecialtyResponse.cs`. Large features add collaborator subfolders (`Invoices/Pricing`, `Payments/PaymentPoster`).
- **Names:** `{Verb}{Entity}Command`, `Get{X}Query`, `...Handler`, `...Validator`, `{Entity}Response`. Routes are `api/{kebab-plural}`. Permission keys are `{Module}.{Entity}.{Action}` (e.g. `HIS.Specialty.Add`).
- **The "no service layer" doctrine drifted.** In practice the code grew concrete collaborators (`PaymentPoster`, `VisitAdmission`, `OrderQuoteService`, `BranchScope`) registered scoped without interfaces. Ewan should allow *domain collaborators* explicitly in the constitution rather than pretend otherwise.
- **DI is inline in `Program.cs`** (about 450 lines). There are no `AddApplication()`/`AddInfrastructure()` extension methods. **Ewan should use per-layer extension methods**; this was a maintainability cost.
- **Middleware order:** startup storage-root validation → `SecurityHeadersMiddleware` (nosniff, DENY, no-referrer, HSTS) → `ExceptionHandlingMiddleware` → (Development: Swagger + `Database.MigrateAsync()`) → CORS `AllowFrontend` (origins from `AllowedOrigins` config) → Authentication → Authorization → `/health` + `/health/ready` (DB `CanConnectAsync`) → `MapControllers`. The file ends with `public partial class Program {}` for `WebApplicationFactory`.
- `SuppressModelStateInvalidFilter = true`, so all validation goes through MediatR. `UnreadableBodyFilter` turns an unparseable body into a bilingual 400. The Kestrel and multipart limit is 25 MiB.

### 1.4 Cross-cutting conventions

| Concern | Senux implementation | Recommendation for Ewan |
|---|---|---|
| **Entity base** | `BaseEntity { Guid Id = NewGuid(); DateTime CreatedAt; DateTime UpdatedAt }`, stamped in the `SaveChangesAsync` override. No CreatedBy/UpdatedBy on the base; actor columns are added per entity. | Keep it, but decide the Id type up front (Ewan's MySQL data uses int ids; migration of legacy data makes `long`/int identity more practical than Guid). Add `CreatedBy/UpdatedBy` on the base if Ewan needs an audit trail. |
| **Soft delete** | **None.** `IsActive` deactivation plus **hard delete refused by the handler when the row is referenced** (ADR-0012; `DeleteSpecialtyCommandHandler` checks about 10 dependants and returns 409). | Laravel Ewan uses `SoftDeletes` on some models. Decide per entity in the design doc; if kept, use `ISoftDelete` + `HasQueryFilter`. |
| **Auditing** | `AppDbContext.SaveChangesAsync` override: domain history recorders (customer history, clinical change log), then timestamp stamping, then numbering, then base. A singleton in-memory `IAuditService` for security events. | Use an EF `SaveChangesInterceptor` instead of a giant override. |
| **Result / envelope** | No Result type. **Every handler returns `ApiResponse` / `ApiResponse<T>`, which is also the HTTP body** (ADR-0002). JSON: `{ isSuccess, message, messageAr, statusCode, count, errorDetails, data }`. Factories `Success(data, msg, status, count, messageAr)`, `Fail(msg, status, errorDetails, messageAr)`, `NotFound`, `Unauthorized`. Controllers return `StatusCode(r.StatusCode, r)`. Create returns 200, not 201. | Keep one envelope, but **match the existing Ewan mobile/Vue contract** (Flutter and Vue already parse the Laravel response shape). Decide this in the design doc; it is the biggest compatibility decision. |
| **Errors** | Business refusals come from handlers as `ApiResponse.Fail(en, status, messageAr: ar)`, never exceptions (ADR-0004). `ExceptionHandlingMiddleware` maps everything else to a bilingual 500 envelope; Kestrel 413 becomes a bilingual 400. JWT `OnChallenge` writes a 401 envelope. | Same. |
| **Validation** | FluentValidation beside each request; `ValidationBehavior` returns 400 `"Validation failed"/"فشل التحقق من الصحة"` with `errorDetails: "Prop: msg \| Prop2: msg"`. **Validators handle shape only.** A business refusal duplicated in a validator hides the bilingual handler message. **Every paged query needs a validator** (`pageNumber=0` became a 500). | Same rule; consider a per-field error dictionary since the FE must show field errors. |
| **Pagination** | No generic type. Queries carry `PageNumber` (default 1) and `PageSize` (validated 1–100/200). The handler does `Skip/Take`, with the total in the envelope `count`. A few reads use `{items,totalCount,pageNumber,pageSize}`. | Pick ONE shape (match Laravel's paginator if the apps depend on `meta`/`links`). |
| **Auth** | ASP.NET Identity Core + JWT Bearer (HMAC-SHA256, `ClockSkew=0`, 60-minute access token). `JwtSettings{Key,Issuer,Audience,ExpiryMinutes}`; startup throws without Key. Claims: `sub, username, email, nameAr, nameEn, tokenVersion, isActive`, one role claim per role, one `permission` claim per permission. **`OnTokenValidated` reloads the user and rejects if `TokenVersion` changed or `!IsActive`** (logout/password change bumps it). The refresh token is a single 64-byte string column on `AppUser` with a 7-day expiry. Lockout after 5 failures for 15 minutes. Login by username (S-115). | Ewan has several actor types (customers, providers, couriers, admins, accountants) and phone/OTP flows; the design doc must define the identity model per actor. Keep `TokenVersion` revocation, which is cheap and effective. |
| **Permissions** | Custom MVC filters in `API/Authorization`: class-level `[Authorize]` (needed for 401 vs 403) + `[AuthorizePermission("K")]`, `[AuthorizeAnyPermission]`, `[AuthorizeRoles]` (with no args means Administrator only). **Administrator bypasses all checks.** Catalogue is the static `PermissionDefinitions.cs`; stored as Identity role claims (`sc_role_claims`, type `Permission`); `RolePermissionsSeeder` grants per role; migrations `HasData` the admin role and user. Parity tests check catalogue = enforced = seeded. A generated role-authorisation matrix (`docs/security/role-authorisation-matrix.md`) and generated `production-role-grants.sql` exist. | Replicate everything **from story 001**. The parity and matrix tests were bolted on late (S-048, S-217, S-265) after repeated review findings. |
| **Localization** | **No resx, no `IStringLocalizer`, no Accept-Language.** Paired fields `NameAr/NameEn` on entities and DTOs (`LookupItemResponse{Id,NameAr,NameEn,Code,IsActive}`), every response has `message` (EN) + `messageAr`, and missing language falls back to the other. `ArabicCoverageTests` pins the count of bilingual refusals; native-Arabic review is a release gate. | Laravel Ewan uses `astrotomic/laravel-translatable` (translation tables) and `mcamara/laravel-localization` (locale from the request). **This is a real design decision:** keep translation tables (data migration fidelity) vs paired columns (Senux style); and `messageAr` vs locale-negotiated message. Decide in the design doc's decision table. |
| **Clock** | `TimeProvider.System` + `IClinicClock` (`UtcNow`, `NowInClinicTime()`, `Clinic:TimeZone = Africa/Cairo`); `FixedTimeProvider` in tests; `UtcDateTimeConverter` on every DateTime. Rule: read the clock once per operation. | Same; Ewan's business time zone goes in config. |
| **Scoping** | No multi-tenancy; `BranchScope` filters rows by the caller's branches (admins or `SC.Branches.AllBranches` see all). | Ewan has provider/vendor scoping, which is the same pattern. |
| **Concurrency** | PostgreSQL advisory-lock "fences" on the UoW (`AcquireDayFenceAsync`, ...), conditional `ExecuteUpdateAsync`, partial unique indexes as backstop; retry 23505 only for derived numbers (ADR-0010). | MySQL has no advisory locks of the same kind; use `GET_LOCK`/row locks or optimistic concurrency, decided per flow. |
| **Logging / ops** | Default MS logging console; Swagger in Development only with Bearer scheme; committed `docs/api/openapi.json` checked by `OpenApiDocumentTests` (`S271_WRITE_OPENAPI=1` regenerates). No rate limiting. | Add Serilog and rate limiting (OTP endpoints need it). Keep the committed-OpenAPI drift test; it is the FE contract. |

### 1.5 Database approach

- **Single `AppDbContext`** (about 150 DbSets) applying `IEntityTypeConfiguration<T>` from the assembly, one file per entity in `Persistence/Configurations/{Module}/`. Typical config contents: `ToTable("his_x")`, max lengths, **filtered unique indexes**, **check constraints** (`"NameAr" IS NOT NULL OR "NameEn" IS NOT NULL`), explicit FK delete behaviour, and a custom `ForeignKeyIndexConvention`.
- **Repository + UnitOfWork** (contracts in Domain): `IQueryRepository<T>` (`GetByIdAsync, FindAsync, Query()` no-tracking, `TrackedQuery()`), `ICommandRepository<T>` (`AddAsync, UpdateAsync, UpdatePartialAsync, DeleteAsync`), `IUnitOfWork` (one typed property per aggregate, transactions, fences, single `SaveChangesAsync`). **Application never touches `AppDbContext`.**
- **Migrations** live in `src/Senux.Infrastructure/Persistence/Migrations`; created with `dotnet ef migrations add X --project src/Senux.Infrastructure --startup-project src/Senux.API`. **Auto-applied on startup only in Development** and by every integration test's init. Production uses `dotnet ef database update` plus SQL runbooks. A test enforces `has-pending-model-changes` clean.
- **Seeding** (`docs/SEEDING.md`, `docs/seeding/SEEDER_TEMPLATE.md`):
  - `ISeeder { Name; Dependencies; SeedAsync(SeedMode) }` with `Fresh|Additive`, topologically sorted by `SeedingSorter`. There are about 26 seeders in `Application/Features/Seeding/Seeders`.
  - Run via `POST /api/seeding?mode=Fresh|Additive`, guarded by Administrator + `X-Seed-Key` header + `Seeding:Enabled` + "Development only".
  - **Because seeding never reaches production**, production changes (role grants) ship as **generated, idempotent SQL** (`docs/seeding/production-role-grants.sql`) that a test executes (`SeedingRunbookSqlTests`).

### 1.6 One vertical slice (pattern to copy)

`HIS Specialties` (master-data CRUD):

| Layer | File |
|---|---|
| Controller | `src/Senux.API/Controllers/HIS/SpecialtiesController.cs`: `[Authorize][ApiController][Route("api/specialties")]`; POST `[AuthorizePermission("HIS.Specialty.Add")]`, PUT `.Edit`, DELETE `.Delete`; GET list/lookup/byId |
| Command + Validator + Handler | `src/Senux.Application/Features/HIS/Specialties/Commands/CreateSpecialty/*` (validator: at least one of NameAr/NameEn, max lengths; handler: case-insensitive duplicate check → 409 bilingual, `uow.Specialties.AddAsync`, `SaveChangesAsync`, `Success(dto, "...", messageAr: "...")`) |
| Query handler | `Query()` → optional search over NameAr/NameEn → `CountAsync` → `OrderBy.Skip.Take.Select(new SpecialtyResponse{...})` → `Success(rows,"Success",200,total)` |
| Entity / config | `Senux.Domain/Entities/HIS/Specialty.cs` (anemic POCO) / `Persistence/Configurations/HIS/SpecialtyConfiguration.cs` |
| Seeder | `Features/Seeding/Seeders/SpecialtiesSeeder.cs` |
| Unit tests | `tests/Senux.Tests/Unit/HIS/Specialties/CreateSpecialtyCommandHandlerTests.cs` (Moq UoW + repos, e.g. `Handle_DuplicateNameAr_Returns409`) |
| Integration | `tests/Senux.Tests/Integration/HIS/SpecialtiesControllerTests.cs` (full CRUD lifecycle over HTTP with a GUID suffix `Uq()`) |

### 1.7 Testing strategy

- **One test project** (`tests/Senux.Tests`), xUnit + plain `Assert`, Moq, `WebApplicationFactory<Program>`. Traits `[Trait("Category","Unit"|"Integration")]`. Names `Subject_Condition_Expectation`. **Parallelization disabled assembly-wide.**
- **Unit** tests mock UoW and repositories and cover pure logic and handler branches.
- **Integration** tests (`IntegrationTestBase : IAsyncLifetime`): per test they build the factory, point the DbContext at a **real, shared, never-reset PostgreSQL on `localhost:5433`**, `MigrateAsync`, converge seeded role permissions, ensure the fiscal period exists, log in as admin, and set the Bearer token. Constitution principle IV: **"Integration testing on a real database only — no repo/UoW mocks."**
  - Because the DB is never reset, tests must be **re-run safe**: GUID/story-prefixed data, FK-ordered teardown, no global count assertions, deleting only what they created.
  - `IsolatedDbTestBase` creates a private DB (via `template1`) for destructive suites (fresh seeding, migration down/up).
- **Convention / "fence" tests** (instead of NetArchTest): `ArabicCoverageTests`, `PermissionDefinitionsParityTests`, `OpenApiDocumentTests`, the role-matrix generator, `SeedingRunbookSqlTests`, seed-file sha256 pins, the pending-model-changes gate, plus per-story **structural fence** files (one declaration, allow-lists that must not widen).
- **Coverage:** coverlet collector only. **No thresholds, no ReportGenerator.** Coverage was not a gate; *red-first demonstrations* were (see §2.4).
- **Full suite:** about 10,093 tests (last run, S-300). It cannot run in one process (>16 GB RAM), so `tests/run-full-suite.ps1 -Tag X` runs **six filtered chunks** (`1-unit`, `2-his-inv`, `3-his-rest`, `4-med`, `5-ga-ip`, `6-other`) with `--no-build`, writing `.fullsuite/{Tag}-{chunk}.txt`. The `.sh` twin schedules the clock-sensitive chunk away from local midnight. Per story, only the **feature-scoped filter** named in `quickstart.md` §1 is run (twice).
- **Build gate:** `dotnet build Senux.sln --no-incremental` (mandatory; an incremental build reports 0 warnings falsely). The baseline is 258 warnings / 0 errors, and **no new warning sites** are allowed.

### 1.8 Docker / local run

- `docker-compose.db.yml`: `postgres:16(-alpine)` on 5432 (the most common dev mode).
- `docker-compose.yml`: `senux-api` (build `src/Senux.API/Dockerfile`, 5001→8080, env-var config `ConnectionStrings__DefaultConnection`, `JwtSettings__Key=${JWT_SECRET_KEY:-…}`, `Seeding__Key`, attachments volume) + `senux-db` with a `pg_isready` healthcheck.
- Root `Dockerfile`: multi-stage `sdk:9.0` → `aspnet:9.0-alpine`, `USER app`, port 8080.
- Config hierarchy: `appsettings.json` (Docker DNS) / `appsettings.Development.json` (localhost) / `appsettings.Production.json` (`Seeding:Enabled=false`). "No `if (isDocker)` checks."
- **Landmine:** dev and tests actually use a *separate* local Postgres on **5433**, while compose uses 5432. This mismatch confused agents repeatedly. Ewan should have one documented test-DB port and a `test_env` in `project.yml`.
- Run: `dotnet run --project src/Senux.API` (https 51353 / http 51354), Swagger `/swagger`, seed via `POST /api/seeding?mode=Additive`, log in with `POST /api/auth/login`.

### 1.9 Architecture docs set (`docs/backend/`, Diátaxis style; written at handover, about S-27x)

- Top level: `overview.md`, `getting-started.md`, `status.md` (delivery snapshot + test results + disposition table), `roadmap.md` (enhancement backlog with columns `Enhancement | Module | Size | What is missing | Register ids`).
- `architecture/`: `system.md`, `modules.md`, `data-model.md`, `cross-cutting.md`, and `decisions/0001…0012` ADRs:
  - clean-arch-cqrs-feature-folders
  - one-envelope-with-arabic-message
  - permission-keys-by-attribute
  - business-refusals-from-handlers
  - one-pricing-authority
  - largest-single-discount-wins
  - many-invoices-per-visit
  - auto-posting-rules
  - periods-closed-per-subsystem
  - concurrency-by-conditional-updates-and-unique-indexes
  - derived-facts-at-read-time
  - referential-deletes-refused-by-handler
- `reference/`: api-conventions, configuration, database, permissions, testing, `modules/*.md`.
- `how-to/`:
  - add-an-endpoint, add-a-migration, deploy-and-grant-roles, run-the-tests, seed-or-reset-a-database.
  - add-a-permission is an 8-step checklist: catalogue → enforce → seeder → carry-over migration → regenerate grants SQL → regenerate matrix → parity/matrix tests → re-login note.

**For Ewan, write `architecture/` + ADRs + `how-to/` at story 001–003, not at handover.** deep-review's `arch_docs` key needs them from the first review. Senux's `project.yml` never set `arch_docs`, so early reviews had no architecture reference except the design doc.

---

## 2. The delivery pipeline end-to-end

### 2.1 Overview

```
Brainstorm (superpowers:brainstorming)  ──►  Design doc  docs/superpowers/specs/YYYY-MM-DD-<topic>-design.md
                                             (decisions D1..Dn + ordered story table)
           │
           ▼  per story (manually, or unattended via story-loop)
speckit-run <ID>   ground-check → specify → clarify(≤5 Q) → plan → tasks → analyze (apply ALL findings) → hand off
           │
           ▼
implement          code · migration · tests · red-first demos   (cheaper model per the user's role split; see 2.6)
           │
           ▼
deep-review <ID>   build + tests as evidence → spec/arch/tasks cross-check + clean-code/test/docs guards
                   → specs/<NNN>-<slug>/deep-review.md  (verdict + severity findings + IMPLEMENTATION FIX TASK)
           │
           ▼
speckit-fix <ID>   apply ALL findings (CRITICAL→LOW) → build → tests → smoke → graph refresh → 1 commit → push every remote → PR per remote
           │
           ▼
merge (story-loop does it: gh pr merge --merge on each remote) → checkout default branch → pull → next story

Periodically / per programme:
qc-test-plan  →  docs/qc-test-plan/<scope>/{index, smoke-suite, functional/<story>.md, coverage-matrix}
qc-playwright-runner / QC-RUN-LOOP  →  headed browser + API execution → results/<story>.md → FAIL-BE fixed, FAIL-FE → frontend-handoff/FE-NNN-*.md
```

Over its life Senux used three eras of this pipeline:
1. **Era 1 (S-001…S-026):** manual. `docs/WORKFLOW.md` describes a Spec AI (Claude) and an Impl AI (Antigravity + Gemini Flash). tasks.md started with a "Flash Instructions" preamble, deep reviews were pasted into chat, and fix plans went to `docs/plans/`. Review and fix repeated "until no HIGH/MEDIUM".
2. **Era 2 (about S-028…S-150):** the skills formalised (`deep-review.md` per story; `speckit-fix` single pass).
3. **Era 3 (about S-150…S-299):** `story-loop` unattended. One agent does everything, with standing instructions, red-first evidence, `verification-record.md`, and terse artifacts.

Final scale: specs 001–299, **deep-review.md in 271 of 304 folders**. Verdicts: about 144 PASS WITH RISKS, about 60 FAIL, about 33 PASS.

### 2.2 Shared config: `.speckit/project.yml`

The single source of truth read by speckit-run, deep-review and speckit-fix. The schema is in `~/.claude/skills/speckit-run/references/project-config.md`, with an example at `references/examples/senux.project.yml`.

| Key | Meaning | Read by |
|---|---|---|
| `specs_dir` | Story folders root (`specs`) | run, review, fix |
| `story_id_pattern` | Regex, group 1 = number; `S-026` → glob `specs/026-*`. Default `'^[A-Za-z]+-0*(\d+)'` | run, review, fix |
| `arch_docs` | List of architecture/decision docs to review against | run, review |
| `src_dirs` / `test_dirs` | Scope "changed files" | run, review |
| `stack` | Label (`dotnet`) | run, review |
| `review_profile` | `deep-review/references/review-profiles/<name>.md`: `base`, `dotnet-efcore`, `node-ts`, `python` | review |
| `build` / `test` / `lint` | Exact commands. `test` must be unfiltered (a filter there is treated as a config bug) | fix |
| `test_env` | Env vars exported only for the test run (e.g. a test-DB connection string) | fix |
| `smoke.type` | `http-login` \| `command` \| `none` | fix |
| `smoke.start`, `ready_log`, `endpoint`, `body`, `success`, `register_endpoint`, `command` | Smoke boot + probe | fix |
| `smoke.environments[]` | `{name, env, precheck?, compose_up?, compose_down?}`, run sequentially | fix |
| `graph_refresh` / `graph_out_dir` | `"/graphify ."` / `graphify-out`; `null` disables | run, review, fix |
| `default_branch` | PR base; committing on it is refused | fix |
| `commit_convention` | e.g. `"S-XXX: <Title> — <summary>"` | fix |
| `remotes[]` | `{name, repo}`: push to each `name`, `gh pr create -R <repo>` each | fix |
| `ship.auto_commit/auto_push/auto_pr` | Default true; false stops at that step | fix |
| `roles.*` | Informational | — |

If the file is missing, the skills auto-detect (sln → dotnet, EF → `dotnet-efcore`, `git remote -v`, compose) and offer to write it. They never guess credentials.

Senux's actual file: `stack: dotnet`, `review_profile: dotnet-efcore`, `build: dotnet build Senux.sln`, `test: dotnet test Senux.sln`, smoke `http-login` on `POST /api/auth/login` with a username body (`local` env on 5433 + `docker` env with compose up/down), `default_branch: master`, two remotes (`origin`, `new-origin`). It did **not** set `arch_docs`, `test_env`, `ship`.

Also required: **`.specify/`** from Spec Kit init (Senux: `speckit_version 0.8.3.dev0`, `branch_numbering: sequential`, `integration: opencode`, `context_file: AGENTS.md`, `script: ps`). It contains `memory/constitution.md`, `templates/{spec,plan,tasks,checklist,constitution}-template.md`, `scripts/powershell`, `extensions/git`, and `extensions.yml`, whose git hooks are: `before_specify → speckit.git.feature` (creates the feature branch, mandatory), optional `speckit.git.commit` before/after each phase, and `auto_execute_hooks: true`.

### 2.3 speckit-run (artifacts only)

- **Triggers:** "Start Story", `/speckit-run`, a bare story ID, "spec out / kick off / plan".
- **Inputs:** `.specify/` (otherwise stop), `.speckit/project.yml`, an optional matching design doc in `docs/superpowers/specs/*-design.md` (newest first, treated as approved intent), the existing `specs/<NNN>-*` folder, an optional graph.
- **Procedure:**
  1. Load config.
  2. **Ground-check (mandatory):** list the entities/endpoints/migrations/services touched; Glob/Grep the code; graphify query (INFERRED results verified in code); produce an **exists-vs-missing table** and classify **greenfield / hybrid / extend-only**.
  3. `speckit-specify`.
  4. `speckit-clarify`: at most 5 questions written back into the spec. This is the only pause, and under story-loop the agent answers with its own recommendation.
  5. `speckit-plan`, then `speckit-tasks`.
  6. `speckit-analyze` → **apply every finding** (no severity cut-off).
  7. Hand off: config used, scope, artifacts, open risks.
- **Outputs:** `specs/<NNN>-<slug>/spec.md, plan.md, tasks.md` (+ `research.md`, `data-model.md`, `contracts/*.md`, `quickstart.md`, `checklists/requirements.md`; late era adds `analysis.md`).
- **Never** writes code, runs tests or commits.

**Artifact formats (as produced in Senux):**
- **spec.md:** header (Branch, Created, Status, **Story: S-0xx**, Screens). Then `User Scenarios & Testing` (User Story N with Priority P1/P2/P3, Why this priority, Independent Test, Given/When/Then Acceptance Scenarios), Edge Cases, `Requirements` (`**FR-001**: The system MUST…`, Key Entities), `Success Criteria` (`**SC-001**`), Assumptions. Superseded lines are struck through in place with the superseding story named. The late-era header adds `Programme: design §5 row N · decision D20 · tracker X`, `Scope: hybrid`, `## Ground truth` (`| Fact | Evidence |`), `## Clarifications (loop)`.
- **plan.md:** Summary; Technical Context table; **Constitution Check** table (`Rule | Status | Notes`); Project Structure (trees with `← NEW`); `DD-n` Design Decisions (Decision / Rationale / Alternatives rejected); for big stories also Entity Definitions, Endpoint Summary, Key Flows.
- **tasks.md:** `- [ ] T0NN [P] [USn] <action> in \`exact/path.cs\` — <details>`. `[P]` = parallel-safe, `[USn]` = traceability. Phases: Setup → Foundational (blocks all) → one phase per user story (tests written FAILING first, then implementation, then a Checkpoint) → Polish. Then Dependencies & Execution Order and Implementation Strategy. Era 1 opened with an implementer preamble (branch, TDD, one task at a time, commit per task, no extra code).
- **quickstart.md (late, the gate document):** §0 pre-flight baseline (warnings/errors); **§1 the scoped test filter** (`FullyQualifiedName~A|~B`; run twice; diff failing *names* vs a baseline); §2 grep gates table (`# | Gate | Command | Before | After`); **§3 red-first demonstrations** (`RD | Mutation | Expected red`); §4 before/after capture.
- **contracts/*.md:** per endpoint, request/response JSON inside the envelope for 200/400/401/404/409 plus validation rules. **data-model.md:** `Field | Type | Rules` per entity, enums, ER sketch, changes to existing entities.

### 2.4 Implement (the step between run and review)

The skills do not implement. The contract comes from `tasks.md` + `docs/STORY-LOOP.md §4`:
- `dotnet build <sln> --no-incremental`; compare warning count and new warning sites with the baseline.
- Unit tests for pure logic; integration tests on the real DB for anything touching storage; a **structural fence** test for properties no behavioural test can catch.
- **Red-first demos** (quickstart §3): mutate the shipped source, build, run, save output to `specs/<folder>/evidence/red/RD-n.txt`, restore, **touch the restored file** (an older timestamp means MSBuild keeps the mutant), rebuild `--no-incremental`. A demo that can't go red is recorded with its reason.
- Migrations: generate **once**, never rename or regenerate. Read the generated file (EF backfills new non-null columns with the CLR default). Check one new migration, zero duplicate `IX_` indexes, and `dotnet ef migrations has-pending-model-changes` clean.
- **verification-record.md:** baselines, every gate + command, red demos, failing-set name-diff, deviations, SC-coverage map.
- Per story also: an FE note (`frontend-handoff/FE-<n>-<slug>.md`, number measured as highest + 1) and a CLAUDE.md section.

### 2.5 deep-review

- **Triggers:** `/deep-review`, "deep review S-0xx", "verify implementation matches the spec". Per the user's global CLAUDE.md: **only when explicitly asked; ground-check first; read every changed file; build + run the relevant tests as evidence; no PASS while build/tests are red or unverified.**
- **Inputs:** `project.yml` (`specs_dir, story_id_pattern, arch_docs, src_dirs, test_dirs, stack, review_profile, graph_out_dir`), `spec.md/plan.md/tasks.md`, the `arch_docs`, changed files, profiles `base.md` + `<review_profile>.md`, the graph.
- **Procedure:**
  1. Ask for the story number (story-loop passes it).
  2. Load the profiles.
  3. Assess graph blast radius (never CRITICAL/HIGH from graph inference alone).
  4. Run **clean-code-guard** on changed src, **test-guard** on changed tests, **docs-guard** on changed docs. Findings are folded in, tagged and verified. Mapping: clean-code imperatives 15–22 → CRITICAL/HIGH, others MEDIUM/LOW; test-guard rules 1, 2, 8 → HIGH, 3, 4, 5, 7 → MEDIUM; docs-guard 1–4 → HIGH.
  5. Cross-check spec (functional truth), arch docs (structure), decisions doc (constraints), tasks (every task actually done, not just ticked), plan (flow).
  6. Apply all 9 base categories.
- **Profiles:**
  - `base.md`: spec compliance, architecture, decisions, clean code, design, security, error handling, tests, performance.
  - `dotnet-efcore.md`: `[Authorize]` everywhere and deliberate `[AllowAnonymous]`; FluentValidation at the boundary; no raw SQL concatenation; no secrets in appsettings; envelope `Fail()` with correct 400/401/403/404/409/422/500, never 200-on-error; rollback on failure; `Include`/projection (no N+1); `AsNoTracking` on reads; async EF only (no `.Result/.Wait/.ToList()`); `Skip/Take` on lists; no DbContext in Application/Domain; unit test per handler, integration test per endpoint via `WebApplicationFactory`.
- **Output:** chat + `specs/<folder>/deep-review.md`:
  - Header: Reviewer, Date, Profile, Evidence (build result, test counts, run twice)
  - `## A. Executive verdict`: `PASS | PASS WITH RISKS | FAIL`
  - `## B. Findings` ordered by severity. Formats used: `Issue n: [SEV] file:lines — what — fix`, later `### Issue n — [HIGH] \`path:59-72\` — headline` with Where/What/Fix, latest a table `| # | Sev | Finding | Action |` with `DR-n` IDs and registered risks `S<story>-O-<n>`
  - `## C. Coverage validation` (✓/✗ per source)
  - `## D. Architecture drift` (`Intended | Actual | Verdict`)
  - `## E. Missing work`
  - `## F. Risk summary` (production/scalability/security)
  - The **fix-delegation block**:
    ```
    IMPLEMENTATION FIX TASK
    Story: S-0xx
    Fix the following issues (ALL severities — CRITICAL → LOW):
    1. [CRITICAL] {File}:{Lines} — {Exact fix instruction}
    Rules: Follow spec.md exactly · Do NOT introduce new abstractions · Modify only the affected files ·
           Re-run the project's test command · Preserve architecture boundaries
    ```
    A clean pass writes `(none — verdict PASS)`.
- **Severity:** CRITICAL (arch/spec/security violation, wrong prod behaviour) > HIGH (wrong design, missing requirement, test validating broken behaviour) > MEDIUM (maintainability, missing edge test) > LOW (naming, stale comments).
- **Rules:** never edit code, no praise, no invented requirements, verified issues only.
- **Late-era caveat:** under story-loop the same agent reviewed its own work, and S-299's review is labelled "⚠️ Self-performed, not independent". The user's role split (Opus reviews, cheaper model implements) restores independence. Keep it for Ewan.

### 2.6 speckit-fix

- **Triggers:** `/speckit-fix <id>`, "fix and ship", "apply the review fixes and open the PR". It runs **once**, with no loop back to review.
- **Inputs:** `deep-review.md` (missing → stop; never from chat memory), `project.yml` (`build, test, test_env, smoke.*, graph_*, default_branch, commit_convention, remotes, ship.*`), `gh` authenticated for every remote repo, git remotes named as in config, docker (only if a docker smoke env is configured), graphify (optional).
- **Procedure:**
  1. Parse the fix block.
  2. Apply **every** item, touching only the named files (impossible or spec-contradicting → stop and report).
  3. **Build gate**; optional story-scoped test; then **full `test` once with `test_env`**. DB unique-constraint failures are treated as residue, not code bugs.
  4. **Smoke gate** per environment. Docker: never auto-build, ask the user to `compose up --build`, hit the mapped port. Local: start, wait for `ready_log`, POST login; 200 + token = pass, 401 from a reachable endpoint is acceptable, refused/500/boot failure = fail.
  5. Full graph refresh (committed).
  6. Refuse if on `default_branch`; `git add -A`; one commit per `commit_convention`.
  7. Push to each remote.
  8. `gh pr create -R <repo> --base <default_branch>` per remote, body linking deep-review.md.
  9. Report.
- **Never merges.** story-loop does the merge.
- **Conflict to resolve for Ewan:** story-loop's standing rules ("feature-scoped tests only, skip Docker, skip graphify") override speckit-fix's full-suite and smoke gates. Senux accepted this to keep the loop fast once the suite passed 10k tests. For Ewan, keep the full suite while it is small (under ~2k tests), and switch to scoped + periodic chunked full-suite runs later. Write the choice into `STORY-LOOP.md §1`.

### 2.7 story-loop

- **Triggers:** "story loop", "keep going through the stories", `/story-loop S-235`.
- **The skill is a pointer.** The authority is **`docs/STORY-LOOP.md` in the repo**, written so any agent (Claude, GLM via OpenCode `/story-loop`, Codex) can resume with nothing else. AGENTS.md maps harnesses to it (`.opencode/command/story-loop.md`).
- **Choosing the next story:** the ID in the arguments if given. Otherwise take the **lowest Build #/Order row of the *current programme* design doc** that is not merged. `STORY-LOOP.md §2` names which doc and section is current. **Recount from `git log master`, never from CLAUDE.md** (it drifted 16 consecutive times, because a cycle writes its CLAUDE.md section before merging).
- **Loop:** speckit-run → implement → deep-review → speckit-fix → `gh pr merge <N> -R <repo> --merge --delete-branch=false` on each remote → `git checkout master && git pull` → next, **in the same turn**. It stops only for a genuinely blocking ambiguity, an unfixable red build, or an explicit instruction. It never pushes while the build is red or the scoped filter shows a new failure.
- **Standing instructions** (Senux §1): skip Docker; feature-scoped filters only; skip graphify; answer clarify questions yourself and record them as decisions; merge and continue without reporting back. Per story, report briefly (shipped, measured, found, PR links).
- **Implementation delegation is not built in.** The loop agent wrote the code itself. Your global CLAUDE.md wants the cheaper model to implement. For Ewan, add an explicit "implement" sub-step in `STORY-LOOP.md` that hands `tasks.md` to the implementer via a delegate skill (`codex-delegate`, `claude-delegate`, `opencode-delegate`, …), then Opus runs deep-review on the diff.
- **A new project must provide:** `docs/STORY-LOOP.md`, a programme design doc with an ordered build table, the quickstart §1 filter convention, merge rights on every remote, and a delegation decision.

### 2.8 QC: qc-test-plan and qc-playwright-runner (and QC-RUN-LOOP)

**qc-test-plan** (manual plans; never runs tests):
- **Config `.qc-test-plan/config.yml`:** `frontend.{dir,stack,areas_glob,routes_file,screen_registry,base_url}`, `backend.{dir,stack,areas_glob ("**/Controllers/*Controller.cs"),api_prefix}`, `stories.{dir,format: speckit|markdown|none}`, `auth.{admin_role,nonadmin_roles}`, `output.dir` (`docs/qc-test-plan`), `handoffs.{dir,prefix: FE-}`. No credentials.
- **Phases:**
  1. Inventory FE screens/routes/permission gates/menu reachability + BE endpoints/validators/auth, cross-linked, built-vs-spec'd, with acceptance criteria from `spec.md`. **Human gate** on the inventory and file split.
  2. Case design (EP/BVA, CRUD/state, filters/paging, **permissions as non-admin**, i18n/RTL, cross-area). Tags `[built]/[partial]/[gap]`.
  3. Coverage matrix.
  4. Findings `F1…` (Bug / Missing / Design).
  5. Optional FE handoffs.
  6. Branch + commit, and ask before push.
- **Output:**
  ```
  docs/qc-test-plan/<scope-slug>/
    index.md               sign-off · how to run · inventory · coverage summary · findings
    smoke-suite.md         SMK-<AREA>-nnn  (any failure rejects the build)
    functional/<NNN-story>.md   sections A View · B Create & validation · C Permissions (non-admin) · D Language/RTL · E Integration · F Gaps
                           rows: # | Test name | Steps | Expected | Result ☐ ; IDs <NNN>-<nn> (stable, append-only)
    coverage-matrix.md     Area | Feature/Endpoint | Test IDs | COVERED/PARTIAL/GAP ; Story | AC | Test IDs | Status
    HOW-TO-RUN.md          (hand-written) env setup, one login per role, prerequisite seed data
    results/<story>.md     (written by the run loop)
  ```
  Senux scopes: `sc-module, his-module, ga-module, ip-module, doctor-screens, cost-center-tree-redesign, stories-113-250, stories-259-273, stories-282-300`.

**qc-playwright-runner** (executes plan rows in a headed browser). **It is entirely Senux-hardcoded and has no config file**, so it must be forked and parameterised for Ewan.
- Plan glob, FE `http://localhost:4200` (hash routes), API `http://localhost:5001`, Chrome path.
- `references/credentials.md` (per-role seeded users); FE token storage (`currentUser` in local/session storage, field `token`).
- `scripts/run-test.mjs` template: Playwright **library** (not MCP), `headless:false`, `PAUSE_MS=1100`, `login(role)`, `openScreen(route)` with hard reload, `pickOption` for ng-select, `makeRequestSniffer`, `apiGet`, screenshot on error, returning `{verdict, evidence}`.
- **Per test:** grep the ID → read FE and BE code first → pre-flight both servers → copy and fill `run-<id>.mjs` → verify the API with curl → verdict `PASS | FAIL-FE | FAIL-BE | BLOCKED | SKIP`. FAIL-FE produces a handoff from `references/handoff-template.md` (Symptom, Cause with file:line on both sides, Required change, Acceptance criteria, Related). FAIL-BE gets the smallest backend fix + build + verify. A stale `[gap]` is re-checked and passed if now built.
- **Git:** branch `docs/fe-0XX-<slug>` or `fix/<slug>`, push to both remotes, one-sentence PR bodies.
- **Report:** §1 summary table (`Test | Tag | Verdict | Layer | Evidence | Action`), §2 non-PASS details, §3 PRs, §4 cleanup/DB state, §5 method notes.
- **Port it as `.qc-runner/config.yml`:** URLs, Chrome path, login selectors, token key, role→user map (password from env), handoff dir/prefix, remotes, DB cleanup command, known-issue list.

**QC-RUN-LOOP (`docs/QC-RUN-LOOP.md` + `tools/qc_run_status.py`)** is the multi-agent version. Several agents (claude-opus, glm, chatgpt-sol) share one working tree:
- The board is parsed from `results/STATUS.md`.
- `claim | beat | release` files live in `.qc-run/claims/<story>.claim` (git-ignored); a claim is stale after 90 minutes; there are `_build` and `_git` locks.
- Batches of 6 stories are in `.qc-run-batches.json`.
- FAIL-BE is fixed directly (bilingual, red→green, scoped filter incl. `ArabicCoverageTests`); FAIL-FE goes to `frontend-handoff/FE-NNN`.
- Ship after every story.
- Copy this for Ewan only if more than one agent will run QC concurrently.

### 2.9 Supporting files that made the pipeline work

| File | Role |
|---|---|
| `CLAUDE.md` (552 KB, 5,331 lines) | Per-story log (newest first: branch, decisions, migration name "never rename/regenerate", pins moved, FE note, registered risks), Commands, Architecture, Story Workflow Override, Authorization standards. **Anti-pattern:** it became too large and drifted. Ewan should keep CLAUDE.md short (pointers + landmines) and put the story log in a separate `docs/STORY-LOG.md` or rely on git. |
| `AGENTS.md` | Harness-neutral context (OpenCode) + Spec Kit pointer block + loop pointers |
| `.claude/settings.json` | UserPromptSubmit hook: prompt contains "start story" → inject `docs/WORKFLOW.md` |
| `.claude/skills/` (project copies) | deep-review, story-loop, qc-run-loop, speckit-* |
| `.specify/memory/constitution.md` | v1.1.0, six principles (below) + Constitution Check gates |
| `docs/STORY-LOOP.md`, `docs/QC-RUN-LOOP.md`, `docs/WORKFLOW.md` | Process authorities (WORKFLOW = era 1, superseded) |
| `docs/escalations/<date>-<topic>/` | Client evaluations, scope-deviation audits, the open-work register (`BE-nn` items with Sev/Size/Owner/Status closed by story), FE→BE requests |
| `docs/handoff/`, `frontend-handoff/FE-NNN-*.md` | FE handoffs (388 files, highest FE-396) |
| `docs/release-checklist.md` | Non-merge release gates (native Arabic review) |
| `tools/qc_run_status.py`, `tests/run-full-suite.{ps1,sh}` | Coordination + chunked suite |

**Constitution v1.1.0 principles:**
1. **Clean Architecture** (non-negotiable).
2. **Lean CQRS, no service layer** (non-negotiable).
3. **Security-first** (non-negotiable): `[AuthorizePermission]` wherever a key exists, *including reads*; class-level `[Authorize]` required; a new key is created already enforced (catalogue + attribute + seeder in one commit); C/U/D handlers audit-log who, what, which resource, when, IP.
4. **Integration tests on a real DB only** (non-negotiable).
5. **Bilingual AR + EN.**
6. **Simplicity & YAGNI.**

Then a Tech Stack section, the Story Workflow, 9 Constitution Check checkboxes, and semver governance.

---

## 3. The design document fed to the loop (shape to reproduce for Ewan)

### 3.1 The master design doc: `docs/superpowers/specs/2026-05-18-senux-design.md` (545 lines)

Header: `# SENUX — Clinic Management System` / `## Master Architecture Design`, then Date, Principal Engineer, **Status: Approved**, Delivery date.

Sections, in order:
1. **Project Overview.** Key/value table (screens, modules, stack, architecture, start, delivery) + **Module Summary** table `Code | Name | Screens`.
2. **Solution Structure.** Project tree + the full `Application\Features\{Module}\{Feature}` tree + per-feature `Commands/Queries/Models` layout.
3. **Architecture Pattern.** Request flow diagram, pipeline behaviors, repository/UoW interfaces (code), multi-table transaction pattern.
4. **Response Envelope.** `ApiResponse<T>` code.
5. **Authentication & JWT.** Token lifetimes, refresh column, claims, TokenVersion.
6. **Database Design.** Provider, DB name, prefixed table list per module, an `IEntityTypeConfiguration` example.
7. **Docker & Local Development.** appsettings per mode, both compose files, mode-switching table.
8. **Story Backlog.** See 3.2.
9. **Timeline Summary.** `Milestone | Date | What's ready`.
10. **Out of Scope.** An explicit exclusion list + "any additions require a Change Request".

### 3.2 Backlog format (section 8)

- Grouped by **Phase → time block / module block** (e.g. "Phase 1: Foundation + Patient Flow + Cashier (May 17 → July 4)" → "Week 1", "Week 2"; "Phase 2" → "GA Master Data", "GA Transactions", "GA Reports", "IP Module").
- Each block is a table `| Story | Assignee | Scope | Screens |`:
  ```
  | S-001 | Ahmed | Solution scaffold: 4 projects, EF Core + PostgreSQL, Identity, JWT (login/refresh/logout/me), Swagger, ApiResponse<T>, ValidationBehavior, ExceptionMiddleware, docker files | Foundation |
  | S-002 | Ahmed | SC: Roles CRUD + assign permissions per role | SC-002, SC-004 |
  | S-012 | Ahmed | HIS: Invoice creation — header + lines + auto-post to GA | HIS-022 |
  ```
- **Story IDs:** `S-NNN`, global, sequential, zero-padded, **not** module-prefixed. The module is the first word of Scope (`SC:`, `HIS:`). Screen IDs are module-prefixed (`HIS-022`, `SC-007a`).
- No priority or dependency columns in the master doc. Order = table order. The first stories were foundation (scaffold → roles/permissions → master data → users), then **S-010 seeding** early.
- **Addendum** table for stories discovered later, with an extra `Origin` column (`screen-test SC-001 → BE-3 / FE-12`), so "the backlog stays the single source of truth".
- Folder mapping: `S-012` → `specs/012-invoice-creation` (Spec Kit `branch_numbering: sequential`; the branch name = the folder name in later eras, `feature/S-001-…` early). Programme cycle codes were embedded in slugs (`165-b5-quick-add`). Known irregularities to avoid: duplicate numbers (013, 041, 048), suffixed folders (`018b`, `121a`), non-numeric folders, skipped numbers.

### 3.3 Programme design docs (how the backlog continued after S-050)

After the master backlog was exhausted, every new batch of work got its own **programme design doc** (produced by brainstorming, sometimes with an adversarial `*-CODEX-REVIEW-R<n>.md` with a `## 1. VERDICT`). The newest is the loop's authority. Shape (e.g. `2026-11-12-critical-test-findings-design.md`):

1. Intent
2. Goals / non-goals / anti-goals
3. **Decisions taken**: `| # | Item | Decision | Why |`, D1…D21. These bind every story and are not reopened by the loop.
4. Item → where it goes (`| Item | Verdict from code | Goes to |`), i.e. ground truth against the code
5. **Stories, build order**: `| Order | Story | Scope | Notes |`. This is the table story-loop walks.
6. Operations steps (not code)
7. Left to the builder

Variants: `2026-10-02-…-remediation-design.md` §6 `| Build # | Story | Phase | Invoice-touching | Migration | Depends on |` (plus §12 sign-off conditions); `2026-09-03-gap-closure-programme-design.md` §15.3 waves `| # | Day | Story | Cycle | Invoice-touching? | What | Status |`, stating "the `#` column is build order and is the sequence authority" and "the status column is a snapshot — recount from git log". Inserted builds get suffixes (`#32a`) and never renumber the others. Other design docs follow **§1 Ground truth (exists vs missing) → §2 Decisions → §3 Story breakdown → per-story sections → Out of scope → Open client questions**.

### 3.4 What Ewan's design doc should look like

Ewan already has `docs/superpowers/specs/2026-06-28-ewan-client-requirements-design.md` (Laravel-era, 3 stories S-CPN/S-COUR/S-ACCT). For the .NET rebuild, write a **new master design doc** in the Senux §3.1 shape, with additions specific to a rewrite:
- §1 overview + **Module Summary** table (codes such as `AUTH`, `CAT` catalogue, `ORD` orders, `CPN` coupons, `COUR` couriers, `ACCT` accounting/invoicing, `NTF` notifications, `ADM`; derive them from the Laravel `routes/` + controllers inventory).
- A **Parity source** column instead of "Screens": the Laravel route(s)/controller each story replaces (`routes/api.php: POST /api/v1/orders`), plus the consuming client (Flutter app / Vue dashboard).
- Decisions table D1…Dn: DB provider (stay on MySQL with spatial vs move to PostgreSQL+PostGIS), id type, envelope compatibility with existing clients, localization model (translation tables vs NameAr/NameEn), auth model per actor, FCM/S3/Redis integrations, cut-over strategy (strangler vs big bang), data migration.
- Backlog tables `| Story | Scope | Parity source | Depends on | Migration? |` using **plain numeric `S-NNN`** so `story_id_pattern` maps directly to `specs/NNN-*`. Avoid the S-CPN-style labels already in Ewan's `project.yml`, which need a manual mapping comment. Start a fresh numbering range or a new specs root (e.g. a separate .NET repo) so they don't collide with Ewan's existing `specs/001-003`.
- A foundation block first: **S-001 scaffold** (4 projects, EF, Identity, JWT, Swagger, envelope, ValidationBehavior, exception middleware, docker), **S-002 roles/permissions + parity test + matrix**, **S-003 lookups/master data**, **S-00x seeding framework**, then feature modules.
- Out-of-scope list + Change Request rule; Addendum table with `Origin`.

---

## 4. "Replicate for Ewan" checklist

Assumes a **new .NET repo/folder** (e.g. `D:\Ewan-DotNet`; final location to be decided) so the Laravel app keeps running during the rewrite.

### 4.1 Repo scaffold
- [ ] `global.json` (pin SDK; .NET 9 to match Senux or the current LTS, decided in the design doc), `Directory.Build.props` (**add** `Nullable`, `TreatWarningsAsErrors` for new code or a warning baseline, analyzers; optionally `Directory.Packages.props` for central versions, which Senux lacked), `NuGet.config` (nuget.org only), `.gitignore`, `.gitattributes`, `.dockerignore`.
- [ ] `Ewan.sln` with `src/Ewan.{Domain,Application,Infrastructure,API}` + `tests/Ewan.Tests` (Senux single project) or `tests/Ewan.{UnitTests,IntegrationTests}`.
- [ ] Packages per §1.2 (MediatR 12.x, FluentValidation 11.x, EF Core 9 + provider, Identity, JwtBearer, Swashbuckle; xUnit, Moq, Mvc.Testing, coverlet). Provider: `Pomelo.EntityFrameworkCore.MySql` (and its spatial plugin) if staying on MySQL, otherwise Npgsql (+ NetTopologySuite for geo).
- [ ] Per-layer DI extensions `AddApplication()/AddInfrastructure()/AddApiServices()` (improves on Senux's inline Program.cs).
- [ ] Base pieces: `BaseEntity`, `ApiResponse<T>` (shape matched to existing Flutter/Vue clients), `ValidationBehavior`, `ExceptionHandlingMiddleware`, `SecurityHeadersMiddleware`, `UnreadableBodyFilter`, `IQueryRepository/ICommandRepository/IUnitOfWork`, `IAppClock` + `FixedTimeProvider`, `ICallerContext`, `AuthorizePermission` filters + `PermissionDefinitions` catalogue, `/health` + `/health/ready`, `public partial class Program {}`.
- [ ] `Dockerfile` (multi-stage, non-root), `docker-compose.db.yml` (DB only), `docker-compose.yml` (api + db with healthcheck), appsettings per environment with secrets via env/user-secrets only. **One documented DB port for dev and tests.**
- [ ] Seeding framework (`ISeeder`, `SeedMode Fresh|Additive`, topological sorter, guarded `POST /api/seeding`, `docs/SEEDING.md`, `docs/seeding/SEEDER_TEMPLATE.md`) as an early story.

### 4.2 Spec Kit + skills config
- [ ] `specify init --here` → `.specify/` (templates, `scripts/powershell`, git extension, `extensions.yml` with `before_specify → speckit.git.feature`, `init-options.json` with `branch_numbering: sequential`, `context_file: CLAUDE.md` or `AGENTS.md`).
- [ ] `.specify/memory/constitution.md` adapted from Senux v1.1.0. Keep Clean Architecture, security-first (class `[Authorize]` + `[AuthorizePermission]` incl. reads, key created already enforced, audit on C/U/D), real-DB integration tests, bilingual AR/EN, YAGNI. **Replace** "no service layer" with "handlers own use cases; shared domain collaborators allowed when used by ≥2 handlers". Add Ewan principles: client-contract parity with the Laravel API, data-migration fidelity, no new warning sites.
- [ ] `.speckit/project.yml`:
  ```yaml
  specs_dir: specs
  story_id_pattern: '^[A-Za-z]+-0*(\d+)'
  arch_docs:
    - docs/superpowers/specs/<date>-ewan-dotnet-design.md
    - docs/backend/architecture/cross-cutting.md
    - docs/backend/architecture/decisions        # ADR folder
    - .specify/memory/constitution.md
  src_dirs: [src]
  test_dirs: [tests]
  stack: dotnet
  review_profile: dotnet-efcore
  build: dotnet build Ewan.sln --no-incremental
  test: dotnet test Ewan.sln
  test_env:
    ConnectionStrings__DefaultConnection: "<local test DB — from env, not committed>"
  lint: null      # or: dotnet format --verify-no-changes
  smoke:
    type: http-login
    start: dotnet run --project src/Ewan.API/Ewan.API.csproj --no-launch-profile
    ready_log: "Now listening"
    endpoint: POST /api/auth/login
    body: '<seeded admin login body>'
    success: "status 200 with accessToken"
    environments:
      - name: local
        env: { ASPNETCORE_ENVIRONMENT: Development }
  graph_refresh: "/graphify ."      # or null
  graph_out_dir: graphify-out
  default_branch: main
  commit_convention: "S-XXX: <Title> — <summary>"
  remotes:
    - { name: origin, repo: <org>/<ewan-dotnet-repo> }
  ship: { auto_commit: true, auto_push: true, auto_pr: true }
  roles: { artifacts_model: opus, implementer_model: cheaper }
  ```
  Keep credentials out of the committed file. Senux committed DB and admin passwords; Ewan should not.
- [ ] `gh auth login` covering every repo in `remotes`; git remote names identical to config.
- [ ] Optional: graphify run once to create `graphify-out/`.

### 4.3 Docs to create before story 001 ships
- [ ] Master design doc (§3.4 shape), `Status: Approved`.
- [ ] `docs/STORY-LOOP.md` adapted:
  - §1 standing instructions (decide Docker / full vs scoped tests / graphify / clarify policy)
  - §2 "which story is next" pointer to the design doc table
  - §3 ground-check (**use the Laravel implementation as the "prototype"**: read the controller, request validation, resource/transformer and the Flutter/Vue call site before speccing)
  - §4 implementing rules (`--no-incremental`, red-first demos, migration rules, shared-DB rules)
  - §5 house rules
  - §7 ship commands for Ewan remotes
  - **an explicit implement-delegation step**
- [ ] `docs/WORKFLOW.md` (short per-story human reference) or drop it in favour of STORY-LOOP.md.
- [ ] `CLAUDE.md` (short): Spec Kit pointer to the active plan, commands, ports, landmines (§5), "recount from git log". Add a `.claude/settings.json` UserPromptSubmit hook that injects STORY-LOOP/WORKFLOW on "start story" (optional).
- [ ] `docs/backend/architecture/{system,modules,cross-cutting,data-model}.md` + `decisions/0001…` ADRs (envelope, permissions-by-attribute, refusals-from-handlers, referential-deletes-refused, concurrency, localization model, id strategy, Laravel parity).
- [ ] `docs/backend/how-to/{add-an-endpoint,add-a-migration,add-a-permission,run-the-tests,seed-or-reset-a-database}.md`.
- [ ] `docs/backend/reference/testing.md` with the integration-test rules (own your data, GUID suffixes, child-before-parent teardown, never delete what you didn't create, isolated DB for destructive tests, fixed clock, prove the test can fail).

### 4.4 Tests and gates from day one
- [ ] `IntegrationTestBase` (WebApplicationFactory, test DB, migrate, admin login) + `IsolatedDbTestBase`. **Decide:** shared persistent DB (Senux; needs the resilient-integration-tests discipline) vs **Testcontainers per run** (removes the whole residue class of findings; Senux referenced but never used it). Recommendation: Testcontainers or a DB reset per run, plus a real-DB rule.
- [ ] Fence/convention tests from S-001/S-002: permission catalogue parity, role-authorisation matrix generator, committed `docs/api/openapi.json` drift test, bilingual-message coverage, pending-model-changes gate, migration-has-no-duplicate-index check.
- [ ] `tests/run-full-suite.ps1` (chunked by namespace, fresh tag per run) once the suite grows.
- [ ] Coverage: coverlet + ReportGenerator with a threshold (Senux had none; add one if wanted, as a gate in `project.yml test`).
- [ ] **Parity contract tests** (Ewan-specific): for each migrated endpoint, assert the JSON shape matches the Laravel response the Flutter/Vue apps consume (golden files captured from the Laravel API).

### 4.5 QC
- [ ] `.qc-test-plan/config.yml` (frontend dirs for the Vue dashboard / Flutter app, `backend.areas_glob: "src/Ewan.API/Controllers/**/*Controller.cs"`, `stories.format: speckit`, admin + non-admin roles, `output.dir: docs/qc-test-plan`, `handoffs.{dir: frontend-handoff, prefix: FE-}`).
- [ ] A forked, parameterised qc-playwright-runner (`.qc-runner/config.yml`; see §2.8). The Flutter mobile app is not Playwright-testable, so QC for mobile flows is API-level or manual.
- [ ] `docs/qc-test-plan/<scope>/HOW-TO-RUN.md` with per-role seeded users and prerequisite data.
- [ ] Optional multi-agent QC: `tools/qc_run_status.py` + `docs/QC-RUN-LOOP.md`.

---

## 5. Lessons learned (visible in the Senux repo)

The counts are the number of `deep-review.md` files (of 271) that mention the theme, unless stated otherwise.

1. **Ticked ≠ done.** Tasks marked `[x]` but not implemented (27 reviews). Missing 403/audit tests and handler unit tests were the most common gaps. A review must read the test files, not the checkboxes.
2. **Authorization was the top recurring finding** (107 reviews on 403/class-level `[Authorize]`, 91 on catalogue/parity):
   - a missing class `[Authorize]` returns 403 instead of 401;
   - `.View` keys were seeded but never enforced;
   - keys must be catalogued, enforced and seeded together;
   - grants SQL and the matrix must be regenerated (`S217_WRITE_SCRIPT=1`, `S265_WRITE_MATRIX=1`, `S271_WRITE_OPENAPI=1`);
   - test RBAC as the named role, since Administrator bypasses everything;
   - **tests must never add claims to a built-in role** (one did, causing 89 matrix mismatches).
   → Build the parity and matrix machinery in story 002.
3. **Bilingual messages** (145 reviews): refusals must come from the handler with `messageAr`. Validator messages collapse to an English "Validation failed". A coverage test pins the count, and native-Arabic review is a release gate.
4. **Shared-DB residue** (75 reviews): a never-reset DB led to unique-constraint collisions (`23505`), FK-order teardown failures that poison the next run, and 11,527 of 11,540 users being test rows (BE-44). A blanket wipe helper turned 828/828 green into 17 failures. **Diff failing tests by name against a baseline, never by count**, and run twice. → Prefer per-run DB isolation for Ewan.
5. **Unhandled 500s instead of refusals** (110 reviews): paged queries without a validator (negative OFFSET), DB constraints hit before a handler check, non-nullable `MaxAsync` on an empty set (project to `(int?)`), concurrent losers surfacing 23505.
6. **Concurrency** (125 reviews): `DbSet.Update` from a stale read silently reverts concurrent changes. `ExecuteUpdateAsync` bypasses `UpdatedAt` stamping. Use deterministic lock order, `try/catch{rollback;throw}` around explicit transactions, and retry 23505 only for derived numbers.
7. **Performance:** missing `AsNoTracking` (69 reviews), N+1 (59).
8. **Migrations:** "never rename/regenerate" is the most repeated phrase in CLAUDE.md (about 94 times), because isolated DBs replay history.
   - Read the generated file (CLR-default backfill).
   - Watch the `HasDefaultValue` trap: EF stored the DB default for an inserted 0; fix with `HasSentinel(-1)` (found by E2E in S-300).
   - Avoid `IX_` twins.
   - Identity re-hash `UpdateData` noise.
   - Migrate *before* seeding.
   - Production has no auto-migrate.
9. **Seeding is Development-only**, so production data changes need generated, tested SQL runbooks. Fixtures the seeder might not provide must be seeded by the test: a conditional early `return` made a fence assert nothing.
10. **Time:** use one clock read per operation, compare in business-timezone `DateOnly`, and remember `"hh"` vs `"HH"`. Clock-sensitive suites fail near local midnight; the full-suite script schedules around it.
11. **Build evidence:** only `--no-incremental` gives a true warning count; keep a fixed baseline (258) with no new sites. **Red-demo restore trap:** a restored file keeps an older timestamp, so the mutant stays compiled. Touch it and rebuild.
12. **Gate-comment trap** (fired 13 times): a grep gate is defeated by a comment naming the forbidden token. Reword the comment, never the gate. Also don't name helpers after framework tokens (`NotFound()`).
13. **Documentation drift:**
    - CLAUDE.md story status was wrong 16 times in a row; recount from `git log`.
    - The SPECKIT pointer blocks in AGENTS.md/CLAUDE.md went stale.
    - The story-loop skill pointed to an old programme section.
    - CLAUDE.md cited four AUTHORIZATION_*.md files that don't exist.
    - The two remotes carried identical work under different SHAs ("phantom diff"): merge the other remote's master before opening the PR.
    - `.fullsuite/` reused tags hid old logs.
    → Keep one remote if possible, keep CLAUDE.md small, and make docs pointers that a test or git can verify.
14. **Scope discipline:**
    - The design row is often incomplete; ground-check against the real source (Senux: the client's HTML prototype, whose strings were inside `<script>` blocks; Ewan: the Laravel code and app call sites).
    - New validations are change-scoped on update so stored records aren't refused (BE-48).
    - Unconfigured cases stay open rather than locking users out on deploy day.
    - Corrections are new documents, never edits to history.
    - At most one story touching a hot area (invoices) at a time.
    - Escalations and client evaluations were answered with dated folders under `docs/escalations/` and an open-work register (`BE-nn`, closed by story number).
15. **Self-review isn't independent:** late Senux reviews were self-performed under story-loop and labelled as such. Keep Ewan's role split (cheaper model implements, Opus reviews) inside the loop.
16. **Full-suite scale:** above ~10k tests the suite needs more than 16 GB in one process and must be chunked. Plan the chunk script before it hurts.
17. **Environment:** Windows (PowerShell 5.1, `-SkipCertificateCheck` for local HTTPS, Python CLIs need `PYTHONUTF8=1`); the DB port mismatch (compose 5432 vs dev/test 5433) confused agents; Docker smoke was routinely skipped as too slow.

---

## Appendix: key Senux paths

- Design: `D:\senux\docs\superpowers\specs\2026-05-18-senux-design.md`, later programmes `2026-09-03-gap-closure-programme-design.md`, `2026-10-02-client-evaluation-v2-remediation-design.md`, `2026-11-12-critical-test-findings-design.md`
- Process: `D:\senux\docs\{STORY-LOOP,QC-RUN-LOOP,WORKFLOW,SEEDING,release-checklist}.md`, `D:\senux\AGENTS.md`, `D:\senux\CLAUDE.md`
- Config: `D:\senux\.speckit\project.yml`, `D:\senux\.specify\memory\constitution.md`, `D:\senux\.qc-test-plan\config.yml`, `D:\senux\.claude\settings.json`
- Example stories: `D:\senux\specs\001-solution-scaffold`, `002-roles-permissions`, `012-invoice-creation` (era 1), `040-*` (deep-review era 2), `260-refund-integrity`, `299-accountant-duties` (era 3)
- Code: `D:\senux\src\Senux.API\Program.cs`, `src\Senux.Application\Common\Models\ApiResponse.cs`, `src\Senux.Application\Common\Behaviors\ValidationBehavior.cs`, `src\Senux.Infrastructure\Persistence\AppDbContext.cs`, `src\Senux.API\Authorization\`, `src\Senux.Application\Features\SC\Permissions\Models\PermissionDefinitions.cs`
- Tests: `D:\senux\tests\Senux.Tests\Integration\{IntegrationTestBase,IsolatedDbTestBase}.cs`, `tests\run-full-suite.ps1`
- Skills: `C:\Users\user\.claude\skills\{speckit-run,deep-review,speckit-fix,story-loop,qc-test-plan}\`, `C:\Users\user\.agents\skills\qc-playwright-runner\`
