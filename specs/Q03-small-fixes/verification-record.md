# Verification Record: Q-03 — small backend fixes

**Date:** 2026-12-09 · **Branch:** `q03-small-fixes` (from `origin/main` a9ef5cd) · **Verifier:** Claude (decisions taken on the owner's behalf)

## Baseline
Full integration suite on the fixed code before the test updates: 322/350 pass, 28 fail — every failure asserted the
Laravel text this story changes (Arabic in English answers, raw keys, `pay_type_trans` keys, the unparenthesised
category search, the whole-name feature search). They were updated to the new text with a `Q-03 (F…)` reason; no
other test depended on the changes. The unit suite needed the same for English validation field names
(`ValidationParityTests` compares Laravel's recordings through the removed-names list).

## Evidence
| Gate | Command | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln --no-incremental` | 0 errors, 0 warnings |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean |
| Q-03 tests | `dotnet test --project tests/Ewan.IntegrationTests --filter-trait "Category=Q03"` (+ unit Q03) | 7/7 integration; unit `PageUrlTests` 6, `LocalizationCoverageTests` (one case per key) |
| Affected stories | integration `Q01 Q02 Q03 S020 S021 S022 S024 S046`; then `S030 S036` | 77/77; 18/18 |
| Unit suite incl. OPEN fence | `dotnet test --project tests/Ewan.UnitTests` | 1507/1507 pass |
| Full suite (S003 replay, S005 traceability, all integration, unit) | `dotnet test --solution Ewan.sln --no-build --coverage …` | 1970/1972 (60 min); the 2 failures were tests asserting old text in steps the first pass had not reached (S-038 Arabic verify message, S-030 `this_user_not_store`) — updated, S030/S036 re-run green; replay 111/111 |
| Coverage | `tools/coverage-gate.ps1 -ResultsDirectory TestResults` | first run: `PageUrl` branch 95% (the compiler's null branch of `string + StringBuilder`); fixed with `query.ToString()`; final full run: **PASS — 614 classes at 100% line and branch**; tests 1971/1972, the one failure a MySQL "Command Timeout expired" in S-025 `reject-reasons-writes` (environmental, the Docker MySQL; the same scenario passed in the first full run) |
| Red demos R1–R8 (`evidence/red/`) | Laravel's behaviour restored at one site each | R1 1 + 5 unit · R2 1 · R3 1 · R4 1 · R5 2 · R6 1 · R7 1 · R8 1 + 3 unit; sources restored, rebuilt |
| Goldens | none edited; S-003 replay with a temporary (uncommitted) dump hook | 1st replay: 67/111 scenarios differed at 357 points, all classified (handler texts 194, English field names 112 + 2 updated Q-01 deltas, raw keys 27, `pay_type` 10, English dashboard lines 4, `min_provider_wallet` 1) → `deltas/Q-03.json`; 4 earlier deltas (Q-01 ×2 `code_is_true`, Q-02 ×2 not-found) got their new `.NET` text; 2nd replay: 3 S-028 copies duplicated S-026 entries of the same scenario name (deltas match by name) → removed; full-suite replay 111/111 |
| CI | `build-test` on PR #65 head `fb4974e` | pass (14m39s) |
| Route table | approved addition `POST /api/contributor/fcm_update` (owner S-027) | route gate in the full suite green |
| Secret scan | added lines grepped for keys, tokens, private keys, JWTs | none |

## Corrections to predictions
- Predicted ~199 handler-text steps and 117 attribute-name steps; measured 194 and 114 (2 of them already Q-01 deltas).
- The order list showed Tabby/Tamara as raw keys in both languages (seeded pay types): lines added (`api.orders.pay_type.{tabby,tamara}`).
- F213 and F513 were found by the instance scan and fixed in scope (decision 5).

## Decisions taken for the owner (please review)
`spec.md` Clarifications 1–9: query kept on every page link (one `PageUrl`); `min_provider_wallet` −1,000,000…1,000,000;
category in use refused with 422 `messages` (`category_in_use`); `fcm_update` as an approved addition answering
`{status, data: null, message: ""}`; each language answers in its own words (English validation names dropped, handler
texts translated, F213/F513 included); level-scoped category search; substring feature search; deltas instead of golden
edits; rows owned by the route stories.

## SC coverage
SC-1 → `Page_two_of_a_filtered_product_list_keeps_the_filters` · SC-2 →
`A_positive_minimum_store_wallet_saves_and_absurd_values_are_still_refused` · SC-3 →
`A_category_with_sub_categories_or_products_is_not_deleted` · SC-4 →
`The_apps_push_token_refresh_is_recorded_for_the_signed_in_account` · SC-5 →
`English_answers_are_english_and_arabic_answers_stay_arabic`, `LocalizationCoverageTests` · SC-6 →
`The_sub_category_search_stays_inside_its_parent`, `The_feature_search_matches_part_of_a_name`.

## Traceability
Eight `branch:Q-03:*` rows (owners S-007, S-008 ×2, S-020, S-022 ×2, S-024, S-027), each with tests (and goldens) that
resolve; two S-022/S-024 test names changed with the behaviour and their matrix references with them.

## Frontend impact
`frontend-handoff/FE-35-small-fixes.md` — Vue Admin: drop the min-wallet warning, `Deleter.vue` shows `messages` on
failure (open row FE-35, Z-01); optional clean-ups (category keyword label, `pay_type_trans` workarounds in both
portals). Flutter: no change (already posts `fcm_update`; follows `links.next`).

## New register rows
DEC-Q03 (decisions, closed), FE-35 (→ Z-01). No new Q-05 rows. F213 and F513 moved from Q-05 to Q-03 and closed.
