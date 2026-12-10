# Verification record: F-04 vendor statements and payouts

| Check | Command / source | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln` | 0 errors |
| F04 facts | `--filter-trait Category=F04` (integration) | 4/4 green (incl. two concurrent payouts: exactly one recorded) |
| Affected suites | F01–F04 R02 R03 S016 S017 S018 S022 S030 S031 S032 S033 S049 S050 Q05 | 125/131 first: six S-016/S-017/S-018/S-022 cases pinned the lookups behind admin keys (deep review #8) → removed; S016–S022 53/53 |
| Unit project | whole project | 1603/1603 (catalog: 14 additions, staff lookup cases) |
| Red demos | `evidence/red/R1..R5` | all red — R4 (no row lock): both concurrent payouts answered 200; sources restored, rebuilt clean |
| Goldens | full dump: only the Q-05 `superadmin-menu` values (new `accounting.*` keys) → regenerated | full contract replay **115/115** |
| Format | `dotnet format Ewan.sln --verify-no-changes` | first run flagged initializer layout and `Program.cs` imports → `dotnet format --include`; clean |
| Full suite + coverage gate | CI `build-test` | run 48526604645: all tests green, coverage gate failed on an unused record `StatementPeriod` (line 0%) → removed; run 48530635734 **green** (PR #72, merged 1d68ac0) |
