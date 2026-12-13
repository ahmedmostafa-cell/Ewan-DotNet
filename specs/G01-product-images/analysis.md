# Analysis: G-01

| Check | Result |
|---|---|
| Every site behind A1/A2 found | revision creation `OwnProductHandlers.ReviseAsync`; merge `RevisionMerge.CopyImages`/`Replace` and both callers (`ProductVerificationHandlers` verify, `DashboardProductHandlers` V2 revision edit); provider delete `ProviderListingHandlers.Handle(DeleteProductImage)` + `ProviderProductEndpoints.DeleteImage`; admin delete `DeleteDashboardProductImage` (left unchanged, decision 4) |
| Consumer side read | Vue Provider `Form.vue:50` deletes through the provider route; `Deleter.vue:114-121` shows the API `message` of a failed delete, so the 422 needs no front-end change; Flutter (client) only reads images |
| Spec ↔ plan ↔ tasks | FR-1 → T003; FR-2/3 → T004; FR-4 → T005, T006; FR-5 → T007; FR-6 → T008–T010; SC-1..SC-6 → T011–T014. Every plan test case maps to a decision |
| Tests pinning old behaviour | two found and listed (T009); no other assertion on revision image counts (`grep -n "Images" tests/Ewan.IntegrationTests/Products/*.cs`) |
| One declaration | storage path stays `ProviderListingHandlers.ImagePath`; the 422 body follows the house fail shape (`status`/`data`/`message`) |
| Consumer contract | no URL, request field or success shape changed; one new 422 on a destructive call (A2); image rows kept stable by the merge (ids no longer change on approval) |
| Schema | none |
| Goldens | none cover file uploads (recorder sends no files); replay must stay green; deltas only if needed |
| Scope moved | none |

## Findings applied
- **F1 (medium, applied):** FR-6 implied an owner rule for data-loss red demos that does not exist; reworded to "G-01 treats data loss the same way".
- **F2 (medium, applied):** the merge key was unstated; added decision 7 with the upload naming evidence.
- **F3 (low, applied):** decision 5 leaves a gap when the deleted photo is the revision's last `product` image: the revision keeps it and approval restores it. Accepted (the alternative empties the revision); covered by the 422 rule on the revision itself.

## Pre-existing, outside G-01 (recorded in `docs/open-points.md` by T013)
- **P1:** `LaravelUploads.UploadImage` names files `<unix seconds>___file_<client name>`. Two images with the same client name (phones often send `image.jpg`) uploaded in the same second get the same name; the second overwrites the first on disk and both rows show one picture. Reproduces Laravel; a fix (unique suffix) changes file names only, no consumer reads them.

No CRITICAL/HIGH findings open.
