# Front-end reply (2026-12-13): backend triage

Source: the front-end dev's `backend-tickets/` (16 tickets + QUESTIONS.md) and `backend-seeder/` (building catalogue patch).
Every ticket was re-checked against `main` @ `19d6238`. Decisions were taken by the backend owner's standing rule (decide by recommendation, record the reason).

## Tickets

| # | Verified in code | Decision | Story |
|---|---|---|---|
| A1 | Yes: `OwnProductFeatures.cs:549` copies originals only when no images are sent; `RevisionMerge.CopyImages` replaces per option | **Accept, critical data loss.** Always copy current images into the revision, then add the uploaded ones. Approval then yields old + new. | G-01 |
| A2 | Yes: `ProviderListingFeatures.cs:185` deletes any own image, no status change, no last-image check | **Accept the minimum:** refuse to delete the last product image (422, translated message). Deleting a photo of a verified product stays immediate, because removing a picture cannot add unreviewed content. | G-01 |
| B3 | Yes: `MyRate` has no images/user/order | **Accept.** Add `images`, `user {id, name}`, `order {id}`. Stores already see the customer name on their orders, so showing it here leaks nothing new. | G-02 |
| B4 | Yes: only `from_date`, `to_date`, `page` | **Accept.** `rate` / `rate[]` filter, plus a `summary {total, average, counts{1..5}}` for the period (additive key, existing fields unchanged). | G-02 |
| B5 | Yes: no notification on `POST client/rates` | **Accept, low.** In-app + push to the store with a new type `new_rate`. | G-02 |
| B6 | Yes: `Details` has no price | **Accept.** Return `price`, `offer_price` per variant; document the update endpoint. | G-03 |
| B7 | Yes: `size_guide` is a URL only | **Accept.** Add `size_guide_id` (existing field unchanged). | G-03 |
| B8 | Yes: save response has no `verification_status` | **Accept.** Add it to `data`. | G-03 |
| C9 | Yes: `SimulationSeeder.NewCategory` puts flags on leaves, roots false; API reads the root | **Accept.** Move flags to roots in the demo seed **and** in the new building catalogue (it repeats the bug: "Interior & Exterior Paints" has the flags, "Paints" does not). | G-04 |
| C10 | Ticket is about `e2e/tests/admin/functional.spec.ts` | **Accept after Ewan-Vue-Admin #38 merges.** Expect `/403`, drop `test.fail` on AD-FN-12. | G-04 |
| C11 | Yes: `ar.json:1169,1183` say «عنوان الفاعلية» | **Accept.** Neutral «العنوان باللغة العربية / الإنجليزية». | G-04 |
| C12 | Yes: generic `something_went_wrong` 422 | **Accept.** Specific message key, same 422 shape. | G-04 |
| C13 | Yes: `rate_titles` reads only `page` | **Accept, very low.** `keyword` on ar/en titles. | G-04 |
| D14 | Reported | **Accept as opt-in.** Paginate only when `page` is sent, so the mobile app (sends no `page`) is unchanged. | G-05 |
| D15 | Yes: `ProviderOrderEndpoints.cs:72` returns 200 `fail` with `""` | **Partly accept.** Fill `message` with the refusal reason now (no consumer can rely on an empty string). Changing 200 to 422 changes what the Flutter app sees, so it waits until the Flutter side confirms it handles 422 there. | G-05 |
| D16 | Yes: `OrderMoney.Page` is always newest first; `own_products` knows only the two popular sorts | **Accept.** `sorted=old_to_new` on both. | G-05 |

All accepted changes are additive or opt-in except A1 (a bug fix) and A2 (a new refusal on a destructive call). No schema change is needed; G-02's notification type is new data only.

## Answers to QUESTIONS.md

| # | Answer |
|---|---|
| Q1 (F216) | Remove the commented-out colour / size section from the provider product form. The provider save takes one price and quantity. |
| Q2 (F515) | No new screens are expected. `GET dashboard/statistics`, `products_without_paginate`, `withdrawals/{id}`, `rates/{id}` (GET and DELETE), `delete_provider_category` are all served by the .NET API; use them where a screen benefits (e.g. statistics on the home page, the withdrawal and rating details dialogs). |
| Q3 (F511) | Delete the admin `providers/requests` screen: the API has no provider-request endpoints (grep finds none), so there is nothing to rebuild it on. |
| Q4 | There is no socket server in the .NET API. Live updates are FCM push plus the notifications list; drop `VITE_BASE_SOCKET_URL`. |
| Q5 | No Swagger / OpenAPI yet. Contracts are in `docs/dotnet-migration/analysis/02-04` and the contract goldens under `tests/Ewan.ContractTests`. A generated OpenAPI document is a possible follow-up. |
| Q6 | `Laravel__AuthenticatedRateLimit` (env `AUTHENTICATED_RATE_LIMIT`), requests per minute per signed-in user, default 240 (see `docs/deploy/README.md`). Per-IP routes (public, sign-in) stay at 60. |

## Seeder patch (`building-catalog-seeder.patch`)

Applied on branch `feat/building-catalog-seeder` (worktree `D:\Ewan-DotNet\wt-seeder`): applies cleanly; `dotnet build` 0 warnings / 0 errors; `dotnet format --verify-no-changes` passes. R02 tests (`--filter-trait "Category=R02"`, Testcontainers): **24 / 24 passed** in 4 min 11 s, including the 5 new catalogue tests and the timing test. The rest of the suite was not run.

Changes requested before merging:
1. **C9 repeated:** move `haveColor` / `haveSize` from "Interior & Exterior Paints" to the root "Paints" (or fold it into G-04).
2. New code comments are Arabic; the repo's code comments are English. Translate them.

## Proposed stories

| Story | Scope | Priority |
|---|---|---|
| G-01 | A1 + A2 product images — `specs/G01-product-images/` (register rows G01-A1, G01-A2 closed) | Critical, first |
| G-02 | B3 + B4 + B5 ratings | Medium |
| G-03 | B6 + B7 + B8 product responses | Medium |
| G-04 | C9 – C13 seed, wording, e2e, search + merge the seeder patch | Low |
| G-05 | D14 – D16 lists, sorting, refusal message | Low |
