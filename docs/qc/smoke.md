# Smoke suite — Ewan (.NET backend + Vue Admin + Vue Provider + Flutter client)

**Goal:** decide in about 45 minutes whether a build is sane enough for the functional suite. One critical path per row, shallow. If any row in sections 0–1 fails, **stop and reject the build**. A failure in a later section blocks only that area's functional file.

Set up first: [README.md](README.md#setup). Use the seeded accounts and the demo password described there. Everything is run through the UI, except row SMK-ENV-001.

> Tags: `[built]` = runnable now · `[partial]` = runs but not as intended (finding in brackets) · `[gap]` = cannot pass on this build (the screen calls a route the .NET API lacks). A `[gap]` row is **expected to fail**: record it, don't reject the build for it.

## 0. Environment

| ID | Screen | Flow | Expected |
|---|---|---|---|
| SMK-ENV-001 | Browser → API host | Open `<api-host>/health`, then `<api-host>/test` | `/health` answers `ok`; `/test` answers `true` |
| SMK-ENV-002 | Vue Admin | Open the admin dev URL (port 3032) | The sign-in page renders in Arabic (RTL) with Email and Password fields |
| SMK-ENV-003 | Vue Provider | Open the provider dev URL (port 3030) | The sign-in page renders with a +966 phone field and Password |
| SMK-ENV-004 | Flutter client app | Launch the debug build on the emulator/phone | The splash screen, then Home loads with sliders, categories and products (guest) |

## 1. Sign-in for every role

| ID | Screen | Flow | Expected |
|---|---|---|---|
| SMK-AUTH-001 | Admin · Sign in | `superadmin@ewan.test` + demo password | Home dashboard: alerts, KPI tiles and charts show real numbers |
| SMK-AUTH-002 | Admin · Sign in | `admin@ewan.test` + demo password, then open Access › Roles | Home loads; Roles shows the access-denied (403) page. Admin may not manage access |
| SMK-AUTH-003 `[partial]` | Admin · Sign in | `accountant@ewan.test` + demo password, then type `/withdrawals` in the address bar | Sign-in succeeds. Home bounces to the access-denied page (F301). Withdrawals then opens with real rows |
| SMK-AUTH-004 | Admin · Sign in (negative) | Sign in with a client account (`client1@ewan.test`) | Refused with an error toast (only staff e-mails exist for this login); the dashboard is not opened |
| SMK-AUTH-005 | Provider · Sign in | +966 `510001000` + demo password | Provider home with the store name and wallet balance |
| SMK-AUTH-006 | Client app · Login | +966 `510100000` + demo password | Home opens signed in; the Profile tab shows client1's name |
| SMK-AUTH-007 | Client app · Login (negative) | +966 `510100029` (client30, banned) + demo password | Red toast "The account is banned by admin …"; the app stays on Login |
| SMK-AUTH-008 | Client app · Register | Register a new phone → OTP `1111` | Success page, then Home signed in |

## 2. Client app (Flutter)

| ID | Screen | Flow | Expected |
|---|---|---|---|
| SMK-CA-001 | Categories → Products | Open a category, switch a sub-category tab, sort by price | Products load; no error page |
| SMK-CA-002 | Providers | Open the Providers tab, search a store name, open a store | The store page shows its categories and products |
| SMK-CA-003 | Search | Search `shirt` (product), then clear history | Results list; history cleared |
| SMK-CA-004 `[gap]` | Product details | Tap any product | **Expected to fail on this build (F100):** a "page not found" error page instead of the product. Record it and use SMK-CA-005 to fill the cart |
| SMK-CA-005 | My Orders → Repeat order → Cart | As client1, in My Orders tap **Repeat Order** on a Delivered order card | The cart shows that order's lines, totals, VAT and shipping |
| SMK-CA-006 | Checkout (cash) | Cart → Checkout → pick the default address → Bill → Cash → Confirm | Confirmation screen; the order shows as Pending in My Orders |
| SMK-CA-007 | Order details | Open the order just placed → Cancel with a reason | Status Cancelled; no wallet credit for an unpaid cash order |
| SMK-CA-008 | Wallet | Profile › My Wallet → See all | Balance and transaction list load |
| SMK-CA-009 | Notifications | Open the Notifications tab, open one | The list loads; the opened item shows as read |
| SMK-CA-010 | Addresses | Profile › Addresses → Add an address with a map pin → Save | The new address is listed and can be made default |

## 3. Provider portal (Vue)

| ID | Screen | Flow | Expected |
|---|---|---|---|
| SMK-PP-001 | Home | Open Home | KPIs, alerts and charts show provider1's data |
| SMK-PP-002 | Products › Add | Add a product with one image, price and quantity → Save | Success toast; the product shows under Pending review |
| SMK-PP-003 | Orders | Open a Pending order → Accept | Status becomes Preparing, with a success toast |
| SMK-PP-004 | Order details | On another Pending order → Reject with reason `Out of stock` | Status Rejected; the reason is shown |
| SMK-PP-005 | Wallet › Withdraw | Request 50 SAR with valid bank data | "Under review" toast |
| SMK-PP-006 | Notifications | Open the list, delete one | The item is removed; the bell count drops |
| SMK-PP-007 | Profile | Open Profile › Store tab, upload a new PNG store image → Save | Success toast; the new image shows on the store tab and the Home store card after reload |

## 4. Admin portal (Vue)

| ID | Screen | Flow | Expected |
|---|---|---|---|
| SMK-AD-001 | Settings hub | Open Settings, click each card (countries, cities, districts, terms, about, privacy, general settings) | Each screen loads real data |
| SMK-AD-002 | Countries | Add a country `QA Land` (+977) → Save; then try to delete Saudi Arabia | The new row appears; the Saudi delete is refused and nothing is deleted |
| SMK-AD-003 | Categories | Add a main category with an image and colour/size flags | Saved; the flags show; its sub-category list opens |
| SMK-AD-004 | Colors | Add a colour; then try to delete a colour used by products (e.g. Black) | Created; the in-use delete is refused |
| SMK-AD-005 `[gap]` | Sliders | Open Sliders | **Expected to fail (F410):** the list cannot load, because the .NET API has no slider routes |
| SMK-AD-006 | Products › Pending | Verify the product created in SMK-PP-002 | It moves to Verified; the client app lists it in its category |
| SMK-AD-007 | Products › Pending | Reject another pending product with a reason | It moves to Rejected; the provider portal shows it under Rejected with the reason |
| SMK-AD-008 | Clients | Open client1 → Transfer balance → Deposit 100 | Balance +100 and a new transaction row; the app wallet shows it |
| SMK-AD-009 | Providers | Open provider1 | The profile, wallet, orders and products tabs load |
| SMK-AD-010 | Orders | Filter by status Finished, open an order, Print invoice | The filtered list; the detail page with items and timeline; the print dialog opens |
| SMK-AD-011 | Withdrawals | As accountant, accept the request from SMK-PP-005 | The row moves to Accepted; provider1's wallet balance drops by 50 |
| SMK-AD-012 | Returned orders · Rates | Open both lists | Real rows; a detail page opens from Returned orders |
| SMK-AD-013 | Coupons | Add a percentage coupon with an image | Created; it appears in the client app's Vouchers list |
| SMK-AD-014 | Send notification | Notifications › Send → Clients, title and body → Send | Success toast; client1 receives it in the app's Notifications |
| SMK-AD-015 | Access | As superadmin: Roles › Add a role with one permission; Admins › Add a manager with role Accountant | Both saved; the new manager can sign in |
| SMK-AD-016 | Bell & profile | Open the bell, click an unread item; open Profile | The badge count drops and the target opens; the profile form loads |

## 5. Features added after the first suite (F-01 … F-08, Z-01)

Smoke only what has a live screen today; the rest is checked once at API level so the build is known to serve it (the
screens are listed in `frontend-handoff/FE-47-consolidated.md`).

| ID | Screen | Flow | Expected |
|---|---|---|---|
| SMK-NEW-001 | Client app › Coupons | Staff target a coupon at client1 only; open Coupons as client1, then as client2 | client1 sees it; client2 does not |
| SMK-NEW-002 | Client app › Cart | client2 applies client1's targeted code | "This coupon is not available to you" |
| SMK-NEW-003 | Admin › Roles (edit) | Open the permission tree | Delivery men, Assign a delivery man, Vendor statements, Cash collections appear |
| SMK-NEW-004 | Provider portal › Wallet | Request a withdrawal; open the admin bell | Staff get a withdrawal notification |
| SMK-NEW-005 | API (no screen yet) | As accountant: `GET /api/dashboard/delivery_agents`, `/accounting/vendors`, `/cash_collections/pending` | 200 with paginated data each |
| SMK-NEW-006 | API (no screen yet) | As superadmin: add a delivery man, assign one Preparing order to him, `GET …/delivery_agents/{id}/sheet` | The order is on his sheet with a receipt code and QR value |

## Notes and limitations (not test rows)

- **Expected failures on this build:** SMK-CA-004 (F100) and SMK-AD-005 (F410). They are backend routes not yet ported, not regressions. The accountant's Home bounce (SMK-AUTH-003, F301) is a front-end defect; continue by typing the target URL.
- **Order matters only across areas:** SMK-AD-006/007 need SMK-PP-002 (or any pending product); SMK-AD-011 needs SMK-PP-005. Everything else is self-contained.
- **Card payments (Tap) are not in smoke.** They need the sandbox prerequisite (README) and are covered in CA2/CA3.
- **Use fresh names and codes on every run** (country names, colour hex, coupon codes). The database enforces uniqueness, and the seed is not reset between runs.
