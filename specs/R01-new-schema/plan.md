# Implementation Plan: New Database Schema (R-01)
**Spec**: `spec.md` · **Design**: `docs/design/R-01-schema-design.md` (data model = §3 + §7–§9; this plan does not
repeat it).

## Technical context
.NET 10, EF Core 10, Microting MySQL provider 10.0.14 + NetTopologySuite, MySQL 8.0 (Testcontainers), xunit.v3,
AwesomeAssertions. Constitution gates: warnings-as-errors, analyzers on, 100% coverage on Domain (model types
constructed by unit tests), no secrets.

## Rule change (rev 4)
Design D3 "database-first, no migrations" is superseded by rev 4 for the **new** schema: EF Core code-first with
migrations under `src/Ewan.Infrastructure/Data/Migrations` (tool-generated; analyzers off for that folder only).
`docs/STORY-LOOP.md` §4 and `.speckit/project.yml` are updated to say so.

## Structure
| Path | Content |
|---|---|
| `src/Ewan.Domain/Model/` | `Base.cs`, `People.cs`, `Geography.cs`, `Catalogue.cs`, `Commerce.cs`, `Money.cs`, `Content.cs`, `GlobalSuppressions.cs` |
| `src/Ewan.Infrastructure/Data/` | `AppDbContext.cs` (conventions + per-area configuration), `AppDbContextFactory.cs` (options + design time), `TimestampInterceptor.cs`, `Migrations/` |
| `src/Ewan.Infrastructure/DependencyInjection.cs` | registers `AppDbContext` (raw `ConnectionStrings:Ewan`, timestamp interceptor) beside the legacy context |
| `tests/Ewan.UnitTests/Data/ModelTests.cs` | defaults, naming, constructibility |
| `tests/Ewan.IntegrationTests/Data/NewSchemaTests.cs` | migration + constraint behaviour on MySQL 8 |

## Key decisions
- Conventions: snake_case columns, English-plural tables (explicit `order_status_history`, `returns`), strings
  varchar(255) unless long text/JSON (`text`), decimals 18,2.
- `is_live` = `CASE WHEN deleted_at IS NULL THEN 1 ELSE NULL END` STORED, part of the user unique indexes (§8.3).
- Entity name `OrderReturn` maps to table `returns` (CA1716: `Return` is a VB keyword); `Permission`,
  `RolePermission`, `CashCollection` keep design names with a scoped CA1711 suppression.
- Circular FK checkout ↔ representative order is nullable on the checkout side.

## Verification
See `quickstart.md`.
