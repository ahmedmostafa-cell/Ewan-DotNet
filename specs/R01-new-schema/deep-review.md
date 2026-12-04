# Deep Review: R-01 New Database Schema

> **SELF-REVIEW** (loop approach A: the same agent implemented and reviewed). The design itself was reviewed
> independently by Codex over 4 rounds (SIGN-OFF, design §10); this review checks the implementation against it.

## A. Verdict
**PASS** — after the fixes below were applied on the branch (all verified by tests).

## B. Findings
Issue 1: [CRITICAL] `src/Ewan.Infrastructure/Data/AppDbContextFactory.cs` — the new and legacy contexts shared EF's
internal services; whichever model was built first fixed the `tinyint(1)` mapping, so the legacy model failed to
validate (18 integration tests red in the full run; would break the running API, which registers both) — **fixed**:
dedicated internal service provider; regression test + red demo R4.
Issue 2: [HIGH] `src/Ewan.Domain/Model/People.cs` — provider store image missing (design §7.3) — **fixed**
(`Provider.ImageFile`, analysis A1).
Issue 3: [HIGH] `tests/Ewan.UnitTests/Architecture/NoMigrationsFenceTests.cs`, constitution III/VII,
`docs/STORY-LOOP.md` — encoded the retired rev 3 rule "no migrations" — **fixed**: constitution 2.0.0 (owner-approved
rev 4), fence now allows migrations only for `AppDbContext` in `Data/Migrations`, legacy context still none.
Issue 4: [MEDIUM] `AppDbContext.Translated` — redundant single-column index on every translation table next to the
unique (parent, locale) index — **fixed**, migration regenerated.
Issue 5: [MEDIUM] cart lines cascaded from the listing-variant side and table plurals were wrong (`categorys`, …) —
**fixed** before tests (SQL read per STORY-LOOP §4).
Issue 6: [LOW] `ProviderListingVariant.Version` is a concurrency token EF does not increment — accepted: the stock
writer (Phase P checkout) increments it; recorded in spec clarifications.
Issue 7: [LOW] Rules the design keeps in code, not the database (coupon audience = exactly one mode, payment purpose ↔
owner consistency, phone normalisation, case-insensitive email relies on the utf8mb4 `_ai_ci` default collation) —
accepted: enforced by the owning P/F stories; listed for their ground-checks.

## C. Coverage
✓ spec.md FR-001…FR-009, SC-001…SC-007 · ✓ design §3 + §7–§9 (analysis A1–A6) · ✓ tasks T001–T020 ·
✓ constitution 2.0.0 (I contract untouched — no endpoint changed; III migrations; V tests on real MySQL, 100% Domain).

## D. Drift
| Intended | Actual | Verdict |
|---|---|---|
| `active_key` (§7.5) | `is_live` (§8.3 supersedes) | OK |
| vendor ledger "refund" (§3.6/§7.7) | sale/commission reversals (§8.6 supersedes) | OK |
| table `returns` | entity `OrderReturn` → `returns` | OK (CA1716) |

## E. Missing work
None for R-01. Seeder R-02, enforcement R-03, legacy removal R-04.

## F. Risks
Production: none (no endpoint uses the new context yet). Scalability: indexes per design; revisit with real query
plans in Phase P. Security: no secrets; design-time connection string is a dummy and opens no connection.

IMPLEMENTATION FIX TASK

Story: R-01

Fix the following issues: (none outstanding — issues 1–5 fixed on the branch; 6–7 accepted with owners)
