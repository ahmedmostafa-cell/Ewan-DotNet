# Verification record: G-01 product images survive review

Branch `g01-product-images` from `main` @ 19d6238. Evidence files under `evidence/`.

| Check | Command / source | Result |
|---|---|---|
| Baseline build | `dotnet build Ewan.sln --no-incremental` on untouched code | 0 warnings, 0 errors |
| Baseline tests | `dotnet test --solution Ewan.sln --no-build --filter-trait "Category=S034" … "Category=S038" --ignore-exit-code 8` on untouched code (`evidence/baseline-products.txt`) | 22/22 green; failing set empty |
| Build | `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors (also after the red demos' restore) |
| G01 facts | `--filter-trait "Category=G01"` (`evidence/g01-run2.txt`) | 7/7 green (`ProductImageReviewTests`); run 1 failed 6/7 on a test-data gap (`limit_num` is required on store), fixed in the test |
| Product suites + coverage | G01 + S034 + S035 + S036 + S037 + S038 with `--coverage` (`evidence/gate-products.txt`) | 29/29 green; failing-set diff against baseline: none (the three changed assertions below pass) |
| Unit project + coverage | `dotnet test --project tests/Ewan.UnitTests --no-build --coverage …` (`evidence/gate-unit.txt`) | 1638/1638 green, including the register fence (`Category=OPEN`) with the G-phase change |
| Coverage gate | `tools/coverage-gate.ps1 -ResultsDirectory TestResults` over the two scoped runs (`evidence/coverage-gate.txt`) | Touched classes: `RevisionMerge` 100% line / 100% branch, `ProviderListingHandlers` 100% / 100%, `OwnProductHandlers` 100% branch, lines 178–179 (the unchanged `FindOwnProduct` success return) not reached by this scoped run — reached by suites outside it, CI runs the full gate. Every other class the script lists is outside G-01 and outside this scoped run. Every new branch (last-photo check: size guide / other photo / last photo; revision copy: none / last photo kept / deleted; merge: revision with and without photos, match / missing / new) is exercised |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean |
| Contract replay | `dotnet test --project tests/Ewan.ContractTests --no-build` (`evidence/contract-full.txt`) | 116/116 green (every golden of `active-stories.txt` replays identically, including S-034…S-038 products); an earlier attempt hung idle for 1 h 40 min and a rerun with `--timeout 45m` stopped at 55/55 green — the third, untimed run completed in 1 h 30 min (machine shared with another worktree's tests) |
| Deltas | — | none: no golden covers file uploads or a last-photo delete (decision 8) |

## Red-first demos (`evidence/red/`)
Each: mutate shipped source, `dotnet build Ewan.sln --no-incremental`, run `Category=G01`, save, restore the file
(byte-identical, checked with `cmp`), touch it, rebuild (0 warnings). Green unmutated: `evidence/g01-run2.txt`.

| Demo | Mutation | Red facts |
|---|---|---|
| R1 (A1, creation) | the copy loop runs only when no `images` are sent (pre-G-01 guard) | 2: `A1_a_revision_with_a_new_photo_keeps_the_originals_and_approval_adds_it`, `A1_the_V2_admin_edit_of_a_revision_merges_the_same_way` |
| R2 (A1, merge, D2) | the merge deletes every product-level image and copies the revision's (no match by option + file) | 4: the three A1 approval facts above plus `A1_a_price_only_revision_leaves_the_images_as_they_were` (row ids change) |
| R3 (A2) | the last-photo check is skipped | 1: `A2_the_last_photo_cannot_be_deleted_but_a_size_guide_can` |
| R4 (D5) | the pending revision's copy is not deleted | 1: `A2_a_photo_deleted_from_the_original_leaves_the_pending_revision_too` |

## Tests changed with a G-01 reason
- `OwnProductEndpointTests` (S035): a revision made with one new image now holds 2 photos + 1 size guide (was 1 image: "sent images are not joined by copies").
- `DashboardProductEndpointTests.V2_editing_a_revision_verifies_it_and_applies_it_to_the_original` (S037): the original keeps its two photos and gains the new one (was "the revision's single new image replaces both"); the reason text of `V2_revision_merges_without_variants_files_or_original` now names decision 10 (its assertion is unchanged).
- `ProviderProductEndpointTests` (S034): the product whose photo the test deletes gets a second photo (decision 11).

## Deviations from plan
- Decision 9: the register fence (`tests/Ewan.UnitTests/OpenPoints/OpenPointsRegisterTests.cs`) gains G-01 … G-05 and G-05 becomes its final story, because the requested open rows (go-live check, P1) were impossible after Z-01.
- Decision 10: a revision without any photo leaves the original's photos (not in plan; keeps the S-037 legacy case green and prevents an empty product).
- Plan cases 1 and 2 are one fact; case 7 also covers the revision's-last-photo case (analysis F3) and a size guide deleted from the original; a seventh fact covers decision 10.
- Laravel goldens and traceability: G-01 is a bug fix outside Laravel behaviour on paths no golden reaches; no `branch:` rows, `active-stories.txt` unchanged.

## SC map
| SC | Evidence |
|---|---|
| SC-1 | build 0 warnings; format clean |
| SC-2 | `ProductImageReviewTests` 7/7; red R1–R4 |
| SC-3 | S034–S038 green in the scoped run (29/29 with G01) |
| SC-4 | coverage table above |
| SC-5 | contract replay above; no deltas |
| SC-6 | `docs/open-points.md`: G01-A1, G01-A2, DEC-G01 closed; G01-GL (D6 go-live check) and G01-P1 open (closing story G-05); triage note links `specs/G01-product-images/` |

## Incident
While taking the baseline, `git stash pop` in this worktree popped another worktree's stash (`WIP on g02-ratings`, stashes
are shared by all worktrees). It was put back unchanged with `git stash store` (same commit 40ce86c) within minutes and
the files it had written here were reverted; no other worktree's files were touched. Stash is not used again.
