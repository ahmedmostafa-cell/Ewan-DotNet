# Verification Record — S-002 Provisional Schema of Record & DB Session Contract

Machine: Windows 10, .NET SDK 10.0.401, Docker 28.3.0, PHP 8.2.31. Date 2026-12-04. Branch `002-schema-session-contract`.

## Ground-check measurements
- Laravel `origin/release` migrations (84) into `mysql:8.0` (8.0.46): 80 tables (79 + `migrations`), all `utf8mb3`/`utf8mb3_unicode_ci`, 121 FKs. `db-scripts/` has no DDL.
- Scaffold (Microting 10.0.14 + NetTopologySuite plugin, `Treat Tiny As Boolean=false`, `GuidFormat=None`, `Convert Zero Datetime=true`): 79 entities; `districts.area` → `Polygon`; tinyint → `sbyte`/`byte`; no `Guid`; one keyless table (`password_resets`).
- No `FLOAT` columns exist (money/coords are `double`/`double(p,s)`) — corrects the analysis hedge about "FLOAT lat/lng".

## Gates (final)
| Gate | Result |
|---|---|
| `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| Full suite (`dotnet test --solution Ewan.sln --coverage …`) | **92/92** passed (S-002: 36) |
| `tools/coverage-gate.ps1` | PASS — 75 classes in scope at 100% line+branch |
| `dotnet format --verify-no-changes` | clean |

## Laravel parity (recorded with PHP/PDO, Laravel mysql connection settings)
| Case | Laravel stores/returns | .NET EF path | .NET factory path |
|---|---|---|---|
| zero_date | `0000-00-00 00:00:00` | = | = |
| invalid_enum | `''` | = | = |
| truncation (`abcdefgh` into varchar(5)) | `abcde` | = | = |
| arabic | identical bytes | = | = |
| emoji_in_utf8 (`ab😀cd`) | **`ab`** (truncated at the 4-byte char) | = | = |
| double_rounding (`12.345` into double(8,2)) | `12.35` | = | = |
| loose_group_by | allowed (1 group) | = | = |
| session | `NO_ENGINE_SUBSTITUTION` / `utf8mb3` / `utf8mb3_unicode_ci` | = | = |

## Red-first demonstrations (`evidence/red/`)
| ID | Mutation | Result |
|---|---|---|
| RD-1 | EF model maps `districts` to `districts_x` | RED — drift tests (tables, columns). *First attempt (`Ignore(PostalCode)` injected before the scaffolded `Property(...)`) was not red: the later `Property` call re-adds the column — mutation ineffective, replaced.* |
| RD-2 | `TreatTinyAsBoolean = true` | RED — raw tinyint test |
| RD-3 | Factory skips the session statements | RED — parity tests (factory path) |
| RD-4 | No `UseNetTopologySuite()` | RED — entity query tests |

## Deviations / findings
1. **Production truncates emoji today**: Laravel's connection charset is 3-byte `utf8`, so any 4-byte character (emoji) cuts the stored text at that point (`ab😀cd` → `ab`). The .NET side reproduces it (parity). Recorded in `docs/dotnet-migration/00-system-and-business-analysis.md` §S-002 findings; changing it would need a schema/charset change (out of scope, D3) — candidate for a post-port decision.
2. Scaffolded entities/context are marked `generated_code` (`.editorconfig`) with `#nullable enable` headers; they are regenerated, not hand-edited.
3. Domain references NetTopologySuite (pure geometry lib) for the one spatial column — plan clarification.
4. The scaffolder's database-level `UseCollation/HasCharSet` (recon server default `utf8mb4_0900_ai_ci`) was removed — not ours; table-level charsets kept.

## Success criteria
SC-001 drift 0 differences (79/79 tables, all columns, PKs, keyless set) · SC-002 79/79 sets queried · SC-003 7/7 cases × 2 paths + session · SC-004 **verified**: `tools/schema/regenerate-provisional-schema.sh D:/Ewan-Laravel/Ewan-Laravel` regenerated the file and `git diff` showed it byte-identical (80 tables) · SC-005 no DDL outside `db/schema/` and test fixtures (no-migrations fence green).
