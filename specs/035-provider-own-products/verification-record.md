# Verification Record: S-035 — provider own products (V1 + V2)

**Date:** 2026-12-06 · **Branch:** `p19-own-products` (main merged in, after PR #38) · **Verifier:** Claude (approach A; decisions taken on the owner's behalf while they were away)

## Evidence
| Gate | Result |
|---|---|
| `dotnet format Ewan.sln --verify-no-changes` | clean (exit 0) |
| `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| Full suite (sequential, with coverage) | **1472/1472 passed**, 0 skipped |
| Coverage gate (full run) | **PASS**: 404 classes in scope at 100% line and branch |
| S-035 golden replays (recorded from Laravel) | passed |
| Red demos R1–R5 (`evidence/red/`) | each failed as intended; sources restored and rebuilt |
| Migration | none (no model change) |

### Gate fixes after merging main
The first full run, after main was merged, passed every test but failed the coverage gate on three classes. Fixes:
- `LaravelValidator`: the new two-letter `Gt`/`Lt` cases changed how the compiler lowers the rule `switch`, leaving 8 unreachable branch edges. They moved into a guard in front of the switch; behaviour is unchanged and their unit tests are unchanged.
- `CountryQueries`: a `Select(CountryView.From)` method group has a cached-delegate branch whose coverage depends on test order. It and four sibling method groups (`CityView`, `ContentView`) became lambdas.
- `ParentProductView.Text` gained a unit test for the missing-locale fallback (`ParentProductViewTests`).

## Decisions taken for the owner (please review)
1. The keyword filter is grouped, so it searches only the provider's own products.
2. Update and delete are scoped to the caller's own products (404 otherwise).
3. Updating `offer_price` works: it is applied to the variant and the listing. Laravel failed on every such update.
4. Delete soft-deletes the product and its revisions. Listings with order or rating history are kept, inactive.
5. V1 follows V2's verification flow: changes to a verified product become a pending revision.
6. A sent `code` is applied.
7. `most_popular` and `least_popular` are served (Laravel always answered 500).

## Frontend impact
See `frontend-handoff/FE-11-provider-own-products.md`: same URLs, fields and shapes; nothing for the apps to change.
