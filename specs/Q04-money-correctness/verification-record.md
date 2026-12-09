# Verification Record: Q-04 — money correctness

**Date:** 2026-12-09 · **Branch:** `q04-money-correctness` (from `origin/main` 4564370 + the Q-03 record commit ea85637) ·
**Verifier:** Claude (decisions taken on the owner's behalf)

## Evidence
| Gate | Command | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln -c Release` | 0 errors, 0 warnings |
| Format | `dotnet format whitespace Ewan.sln --verify-no-changes` | clean after one whitespace pass (CRLF line ends in `TapVerificationTests.cs`) |
| Q-04 tests | `dotnet test --solution Ewan.sln --filter-trait "Category=Q04"` | 44/44 pass (unit + integration) |
| Affected stories | `--filter-trait` `S041` `S043` `S047` `S049` | 20/20 pass |
| Goldens | S-003 replay (all active stories) | 110/111 before the delta; the one difference is S-047 `returns` steps 55 and 58, `data.price_details.total_price_after_returned` 114294.68 (Laravel) vs 114262.68 (.NET): the coupon share Laravel over-credited (E3, decision 7) → `deltas/Q-04.json`; S-047 replay with the delta 1/1 pass. Recorded goldens not edited |
| Red demos R1–R5 (`evidence/red/`) | each restores the old behaviour at one site, rebuilds, runs Category=Q04 | R1 Tap not verified: 1 unit + 2 integration red · R2 out-of-limit money dropped: 1 · R3 `charge/check` unmapped: 1 · R4 checkout free shipping by coupon only: 2 unit + 1 · R5 return credit = coupon percentage: 5 unit + 1; sources restored and rebuilt (0 warnings) |
| Full suite + coverage | CI `build-test` (CI is the gate, same script as local) | 1st run (PR #66 head 18d5494): tests green, coverage FAIL on `WalletHandlers` — `Claimed`'s type pattern (branches 11/14) and the unreachable concurrent-duplicate `catch` in `KeepAsync`; fixed: `Claimed` = `not bool && is_numeric` with unit facts for every input kind, the `catch` removed (a concurrent duplicate meets the unique reference, deep review 6); 2nd run (head 56ff78e, run 48352480383): build, tests and coverage gate PASS (22m) |
| Route table | approved additions `POST /api/{client,provider}/charge/check` (owner S-049) | route gate runs in CI |
| Secret scan | added lines checked for keys, tokens, JWTs; `Tap:SecretKey` unset in every committed file | none |

## Corrections to the task list
The previous session marked T009 (deltas) and T010 (red demos) done before their files existed: the replay had run, but
`deltas/Q-04.json` and `evidence/red/` were empty, and a temporary delta-dump hook was still in `GoldenReplayTests.cs`.
This session wrote the delta from the recorded difference, ran R1–R5, and reverted the hook (not committed).

## Decisions taken for the owner (please review)
`spec.md` Clarifications 1–10. Tap verification sits behind `Tap:SecretKey`: unset means payments are trusted, flagged
and logged, as they are today. The key is set only after the app sends `charge_id` (FE-36). Captured money that is
refused is kept unallocated for review. A card payment must match the checkout total, or else the order's own total.
`charge/check` runs before the card is charged, and out-of-limit money is kept. Cart and checkout share one
free-shipping rule. A returned line is credited what the client paid for it. Goldens get deltas, not edits. The app
ships Tap secret keys, which is reported for rotation.

## Frontend impact
`frontend-handoff/FE-36-money-correctness.md` (→ Z-01): Flutter sends `charge_id`, calls `charge/check` before the
payment sheet, emits `FaildChargeState`, and stops shipping Tap secret keys.

## New register rows
DEC-Q04 (closed), FE-36 (→ Z-01), Q04-N1 exposed Tap keys (→ Z-01), Q04-N2 VAT on returned lines (→ Q-05).
