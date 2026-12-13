# Tasks: G-01

- [x] T001 Ground-check (creation, merge, both merge callers, provider + admin delete, consumer) in spec.md
- [x] T002 Baseline: build `--no-incremental` warning count; run S-034…S-038 + unit project on untouched code, save failing set by name
- [x] T003 FR-1 `ReviseAsync`: always copy the original's product images and size guide, then upload the sent ones; update comments
- [x] T004 FR-2/FR-3 `RevisionMerge.CopyImages`: sync product-level images by (option, file); keep variant rule
- [x] T005 FR-4 `DeleteProductImage`: refuse the last `product` image; result type + 422 fail body in `ProviderProductEndpoints.DeleteImage`
- [x] T006 FR-4 translation key `api.messages.cannot_delete_last_product_image` in ar.json and en.json
- [x] T007 FR-5 delete the pending revision's matching copy (not its last `product` image)
- [x] T008 Tests: `ProductImageReviewTests` (`Category=G01`) cases 1–7 of plan.md
- [x] T009 Flip `OwnProductEndpointTests.cs:471` and `DashboardProductEndpointTests.cs:717-718` with a G-01 reason
- [x] T010 Red-first demos R1–R4 saved under `evidence/red/` (restore + touch + rebuild after each)
- [x] T011 Gates: build 0 warnings, G01 + S-034…S-038 + unit project green, format clean, grep each new type/method for a use (coverage gate)
- [x] T012 Full contract replay; `deltas/G-01.json` only if a difference appears
- [x] T013 `docs/open-points.md`: close A1, A2; add the D6 go-live check (pending pre-G-01 revisions) and P1 (same-second upload names); link from the triage note
- [x] T014 `verification-record.md` (baselines, gates with commands, red demos, failing-set diff, deviations, SC map)
