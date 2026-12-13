# Feature Specification: G-04 — seed data, wording, rate-title search, building catalogue

**Story:** G-04 · **Branch:** `g04-seed-wording` (from `main` @ 19d6238) · **Scope:** extend-only, no migration ·
**Input:** front-end tickets C9, C11, C12, C13 and the `backend-seeder` package (`D:\Ewan-Laravel\Ewan-Laravel\Front end reply\backend-seeder\backend-seeder`); triage `docs/handoff/fe-reply-2026-12-13-triage.md`; owner delegation 2026-12-09.
C10 (e2e AD-FN-11/12) is **deferred**: it depends on Ewan-Vue-Admin PR #38, still open on 2026-12-13; recorded in open-points.

## Ground check (exists vs missing)
| Item | .NET before | Gap |
|---|---|---|
| C9 demo seed (`SimulationSeeder.CatalogueAsync` / `NewCategory`, `src/Ewan.Infrastructure/Seeding/SimulationSeeder.cs:457-487`) | Main categories `HaveColor/HaveSize = false`; clothing leaves `true`. Sizes and the first feature linked to leaves. | The save rule reads the **root** (`ProductRequestChecks.cs:53`) and the API allows the flags on roots only (`CategoryFeatures.cs:203`): products in seeded clothing categories cannot get a colour or size (422). |
| C9 `get_categories_features` (`CategoryExtraHandlers.Handle(CategoriesFeatures)`) | Every colour always; sizes/features of the first category and its ancestors. Vue Admin's product form offers whatever it returns (`views/company/products/Form.vue:545-580`). | Offers colours/sizes the save then refuses. |
| Building catalogue patch | Applies cleanly on 19d6238; build 0 warnings; R02 24/24 (checked 2026-12-13). | Repeats C9 (flags on "Interior & Exterior Paints", not on "Paints"); code comments in Arabic (repo comments are English). |
| C11 (`Lang/ar.json` `validation.attributes` `ar.title` / `en.title`; `en.json` same keys) | ar «عنوان الفاعلية …» (event title); en prints the raw key `field dashboard.ar.title`. | Wrong noun / untranslated. |
| C12 (`DeliveryAgentEndpoints.Destroy`) | `DestroyDeliveryAgent` returns false only when the agent has orders or cash collections → generic `something_went_wrong` 422. | No reason given. |
| C13 (`RateTitleList`, `RateTitleEndpoints.cs:19`) | `page` only. Pattern for reference lists: `ColorList(Keyword, Page)` with `Translations.Any(t => t.Name.Contains(keyword))`. | No search. |
| Goldens | S-022 (`get_categories_features`), rate titles (S-0xx), delivery agents (F-01 tests) | Responses change → `deltas/G-04.json` where recorded. |

Classification: **extend-only**.

## Clarifications (self-answered under the owner's delegation)
- **Decision 1 (C9 seed):** in the demo seed a main category gets `HaveColor = HaveSize = true` when any of its sub-categories is a clothing one; sub-categories get `false`. Size and feature links stay on the leaves.
- **Decision 2 (C9 options):** `get_categories_features` returns colours only when the root of the first requested category has `have_color`, and sizes only when it has `have_size` (empty lists otherwise); with no valid category it behaves as before. Reason: the form then offers exactly what the save accepts.
- **Decision 3 (catalogue):** merge the patch as `--catalog building` (default stays `demo`), with the paint flags moved to the root "Paints" (the catalogue JSON gets root-level `haveColor`/`haveSize`; sub-category flags removed or ignored), code comments translated to English, and the package docs (`README`, `images.csv`, `place-images.sh`, `review-finishing-products.md`) placed under `tools/Ewan.Seeder/catalogs/building/`. A test asserts every catalogue sub-category has no flags and "Paints" has both.
- **Decision 4 (C11):** ar `ar.title` «العنوان باللغة العربية», `en.title` «العنوان باللغة الإنجليزية»; en `ar.title` "Arabic title", `en.title` "English title". Neutral for every form that validates these fields.
- **Decision 5 (C12):** refused delete answers the same 422 shape with `messages` = new key `dashboard.messages.delivery_agent_has_orders` (ar «لا يمكن حذف المندوب لأن لديه طلبات. يمكنك إيقافه بدلاً من ذلك.», en "This delivery agent has orders and cannot be deleted. Deactivate them instead.").
- **Decision 6 (C13):** `GET dashboard/rate_titles?keyword=` filters on the Arabic and English titles (`Contains`), as `ColorList`.
- **Decision 7:** goldens are not edited; differences go to `deltas/G-04.json`.
- **Decision 8 (register, taken during implementation):** the open-points fence forbids any `open` row once Z-01 is delivered. G-04 is added to the fence's planned stories and to "Delivered stories"; C9, C11, C12, C13 and DEC-G04 are `closed`. C10 follows the S055-D2 precedent: Kind `deferred`, Status `wont-fix` with the reason (waits on Ewan-Vue-Admin #38) and the change written in FE-50 §C10 — weakening the fence to allow an open row was rejected.
- **Decision 9 (catalogue shape, taken during implementation):** every root in `building-catalog.json` carries explicit `haveColor`/`haveSize` (false except "Paints"); `CatalogSubCategory` no longer has the flags, so a sub-category flag in the JSON is ignored rather than seeded. The C11 Arabic values keep the leading space their neighbours have.

## Requirements
FR-1..FR-6 = decisions 1–6; FR-7 tests for each (bug case + legitimate case); FR-8 FE-50 note (C9 options now filtered, C12 message, C13 keyword, C11 wording; C10 still pending #38).

## Success criteria
SC-1 build 0 warnings, format clean · SC-2 G04 facts green · SC-3 R02 (seeder), S-022 / category, rate-title, delivery-agent suites green · SC-4 coverage gate · SC-5 replay green with deltas · SC-6 open-points C9, C11, C12, C13 closed, C10 deferred row, FE-50 written.
