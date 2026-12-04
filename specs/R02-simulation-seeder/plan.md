# Implementation Plan: Simulation Seeder (R-02)

## Technical context
.NET 10 console + library in Infrastructure; EF Core `AppDbContext` (R-01); BCrypt.Net-Next (already central) for
demo passwords; xunit.v3 + Testcontainers MySQL 8 for tests. Constitution 2.0.0: no secrets (the demo password is a
documented test credential, never a real one), tests on real MySQL.

## Structure
| Path | Content |
|---|---|
| `src/Ewan.Infrastructure/Seeding/SeedOptions.cs` | scale presets (counts), seed value, clock origin |
| `src/Ewan.Infrastructure/Seeding/SeedData.cs` | curated bilingual names (people, cities, categories, products, colors, sizes) |
| `src/Ewan.Infrastructure/Seeding/SimulationSeeder.cs` | ordered steps: reference → people → catalogue → commerce → delivery → money → content |
| `src/Ewan.Application/Orders/OrderMath.cs` | the Laravel money rules (one declaration, reused by Phase P checkout; analysis A3) |
| `src/Ewan.Infrastructure/Seeding/SeedGuard.cs` | environment / flag / non-empty checks |
| `tools/Ewan.Seeder/` | console entry (`reset`, `seed`), prints demo logins |
| `tests/Ewan.IntegrationTests/Seeding/SeederTests.cs` | invariants, determinism, guard (`Category=R02`) |
| `tests/Ewan.UnitTests/Seeding/OrderMathTests.cs`, `SeedGuardTests.cs` | pure rules |

## Design
- Inserts in dependency order with `SaveChanges` per step (ids needed by later steps); ids are deterministic because
  the database is fresh (AUTO_INCREMENT from 1) and generation order is fixed.
- Timestamps: a fixed origin (2026-11-01 UTC) plus seeded offsets, via the R-01 `TimestampInterceptor` replaced by an
  explicit clock in the seeder context so history looks spread over a month.
- Order lifecycle generator produces status history rows consistent with the final status.
- Fingerprint for determinism = SHA-256 over an ordered dump of key columns of every table.

## Verification
`quickstart.md`.
