# Feature Specification: G-01 — product images survive review

**Story:** G-01 · **Branch:** `g01-product-images` (from `main` @ 19d6238) · **Scope:** extend-only, no migration ·
**Input:** front-end tickets A1 (critical, data loss) and A2 (high), `docs/handoff/fe-reply-2026-12-13-triage.md`;
rev 4 §2 ("fix bugs; keep URLs, request fields and response shapes"); owner delegation 2026-12-09.

## Ground check (exists vs missing)
.NET at 19d6238. Consumer: Vue Provider `origin/feature/provider-product-images` @ 5d68429 (`views/company/products/Form.vue:50`
deletes saved images through `DELETE /provider/products/images/{id}`; `components/global/Deleter.vue:114-121` shows the API
`message` of a failed delete). The Flutter app is client-only and reads the product's images.

| Item | .NET before | Problem |
|---|---|---|
| Revision creation (`OwnProductHandlers.ReviseAsync`, `OwnProductFeatures.cs:547-561`) | Copies the original's product images and size guide **only when no `images` are sent**; then `Upload` adds the sent ones. | A revision made with new images holds only the new ones. |
| Approval merge (`RevisionMerge.CopyImages` / `Replace`, `RevisionMerge.cs:99-140`) | For every option the revision has, deletes **all** the original's images of that option (rows and files) and adds copies of the revision's. | With the creation gap above, approval deletes the original's photos (ticket A1: 3 + 1 new → 1). Every merge also deletes and rewrites unchanged files and renumbers their rows. |
| Merge callers | `ProductVerificationHandlers` (`ProductVerificationFeatures.cs:129`, verify) and `DashboardProductHandlers` (`DashboardProductFeatures.cs:319`, V2 admin edit of a revision). | Both reach the same merge. |
| Provider image delete (`ProviderListingHandlers.Handle(DeleteProductImage)`, `ProviderListingFeatures.cs:185-197`) | Deletes any image of any of the provider's own products (originals and revisions); no count check. | All photos can go; the product stays verified and listed with no picture (A2). |
| Store rule | `OwnProductHandlers.Rules`: `images` required on store. | A product is meant to have at least one photo. |
| Admin image delete (`DeleteDashboardProductImage`) | Unrestricted. | Not in the tickets; the admin is trusted. |
| Tests pinning the bug | `OwnProductEndpointTests.cs:471` ("sent images are not joined by copies"); `DashboardProductEndpointTests.cs:717-718` ("the revision's single new image replaces both"). | Must be flipped with a G-01 reason. |
| Goldens | Laravel's recorder sends no files; the only image-delete golden is `S-034/products` (`images/999999`, 404). | No golden covers these paths; the full replay must stay green. |

Classification: **extend-only** (fix inside three existing handlers; one new translation key; no schema change).

## Clarifications (self-answered under the owner's delegation, 2026-12-09)
- **Decision 1 (A1, creation):** a revision always receives copies of the original's product images and size guide (a
  sent size guide still replaces the copied one), then the sent images are added. Reason: the revision must describe the
  whole product the admin approves.
- **Decision 2 (A1, merge):** approval makes the original's product-level images (options `product`, `size_guide`) equal
  to the revision's, matched by option and file name: an original image whose file is in the revision is kept untouched
  (same row id, same file); one that is not in the revision is deleted (row and file); a revision image the original lacks
  is copied in. Reason: keeps unchanged photos stable (ids the front ends hold stay valid), and a photo the provider removed
  from the pending revision is removed only when the admin approves — which is the review the ticket asks about.
- **Decision 3 (merge, variant images):** first-variant images keep today's rule (the revision's replace the original's
  only when the revision has some). Revisions never copy variant images and the provider form never uploads them; only an
  admin editing a revision can. Out of scope; no ticket.
- **Decision 4 (A2):** the provider route refuses to delete the **last `product` image** of a product (original or
  revision): 422 `{"status":"fail","data":null,"message":<api.messages.cannot_delete_last_product_image>}` (ar «لا يمكن حذف
  آخر صورة للمنتج», en "A product must keep at least one image."). Size guides can always be deleted. Deleting other
  photos stays immediate without review. Reason: removing a photo cannot add unreviewed content; an empty product is the
  real harm. The admin route is unchanged (trusted, needs to remove size guides — ticket B7).
- **Decision 5 (A2 + A1 interplay):** when the provider deletes a photo of a product that has a **pending revision**, the
  revision's copy of that photo (same option and file) is deleted too, unless it is the revision's last `product` image.
  Reason: otherwise approving the revision would bring the deleted photo back.
- **Decision 6 (legacy revisions):** revisions already pending before G-01 may hold only new images; approving one still
  replaces the original's photos (today's behaviour, no worse). The .NET API is not live and the seeder creates no such
  revisions. Recorded as a go-live check in `docs/open-points.md`.
- **Decision 7 (matching key):** images are matched by (option, file name). Uploads are named
  `<unix seconds>___file_<client name>` (`LaravelUploads.UploadImage`); a revision's new upload cannot share a name with an
  original image uploaded in an earlier second, and copies keep the original's name. Duplicate names within one product
  collapse to one match (see analysis, pre-existing P1).
- **Decision 8:** goldens are not edited; any difference goes to `tests/Ewan.ContractTests/deltas/G-01.json` (none expected).
- **Decision 9 (register, taken during implementation):** `docs/open-points.md` could not hold an open row after Z-01 (the
  fence `OpenPointsRegisterTests` refuses any open row once Z-01 is delivered, and any closing story outside its list).
  The G phase reopens the register: G-01 … G-05 join the fence's planned stories and **G-05** becomes the final story
  (no row may be open once it is delivered). The go-live check (D6) and P1 are open rows closed by G-05. Reason: the
  register stays the single list of what is owed, and the closure rule still binds the phase's last story.
- **Decision 10 (merge refinement of D2/D6, taken during implementation):** a revision that holds **no** `product` image
  (made before G-01, or emptied by an admin) leaves the original's photos untouched; its size guide is still synced.
  Reason: an approval must never leave a product without a photo (A2's harm), and a pre-G-01 revision with only a size
  guide behaved this way before (the S-037 test `V2_revision_merges_without_variants_files_or_original` keeps passing).
- **Decision 11 (tests, taken during implementation):** besides the two assertions that pinned A1, the S-034 test that
  deleted a product's only photo (`ProviderProductEndpointTests`, cover image) gains a second photo, since that delete is
  now refused (A2); what it checks — the photo's file path — is unchanged.

## Requirements
- **FR-1** (D1) Revision creation copies the original's product images and size guide whether or not `images` are sent.
- **FR-2** (D2) Approval (verify and V2 admin edit) syncs the original's `product`/`size_guide` images to the revision's by
  (option, file); unchanged images keep row id and file; removed ones are deleted with their files; new ones are copied.
- **FR-3** (D3) First-variant image handling unchanged.
- **FR-4** (D4) `DELETE /api/provider/products/images/{image}` answers the 422 fail body with the new message when the image
  is the product's last `product` image; nothing is deleted.
- **FR-5** (D5) A provider delete on a product with a pending revision also deletes the revision's matching copy (not its
  last `product` image).
- **FR-6** Every fix has a G01 test for the bug case and the legitimate case, and a red-first demo (the owner rule of 2026-12-10
  requires them for money, security and filtering logic; G-01 treats data loss the same way).

## Success criteria
- **SC-1** build 0 warnings; `dotnet format --verify-no-changes` clean.
- **SC-2** G01 facts green: 3 images + 1 new → 4 after verify and after admin edit; unchanged image ids kept; a photo removed
  from the revision is gone after approval; last-image delete → 422 with the message, image and file still there.
- **SC-3** S-034, S-035, S-036, S-037, S-038 integration tests green (with the two flipped assertions).
- **SC-4** 100% line + branch coverage on the touched Application classes (CI gate).
- **SC-5** full contract replay green; `deltas/G-01.json` only if needed.
- **SC-6** `docs/open-points.md` rows for A1, A2 closed and the go-live check (D6) added; the triage note links this story.
