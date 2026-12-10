# FE-47 — Consolidated front-end handoff (Z-01)

Z-01 closes the programme. Every open front-end finding and every earlier handoff (FE-1 … FE-46) was checked against the
**current** front-end code by reading it (2026-12-10):

| App | Repository | Branch | Commit |
|---|---|---|---|
| Admin portal | `Ewan-Vue-Admin` | `feature/ui-unified-shell` | `55cb22a` |
| Provider portal | `Ewan-Vue-Provider` | `feature/ui-unified-shell` | `cb2093a` |
| Client app | `Ewan-Flutter` | `release` | `15ae214` |

The backend side of every row is done (the .NET API serves what each fix needs, unless a row says otherwise). This file
is the single to-do list for the front-end team: each line gives the current state, where it is in the code, and the
change. **FIXED** rows need nothing. Rows that belong together are marked.

## Before anything else — security (Q04-N1)

The client app still embeds the Tap **secret** keys (live and sandbox) in `lib/payments/go_sell/go_sell_service.dart`.
Released builds contain them, so removing them is not enough: the **owner rotates both keys** in the Tap dashboard
(runbook `docs/deploy/README.md` "Tap payment verification", step 2), the new secret goes only to the server (`Tap__SecretKey`), and the app ships
without it (FE-36).

## Work that belongs together

1. **Admin permissions (F300, F301, F400, F401, F501, FE-1, FE-32):** load `admin_side_bar` + `get_my_permissions` after
   login and on start, switch the route/button keys to the API keys (and un-swap the cancel-reason store/update keys),
   and fix the error-page swap (F313) and the 403 handling of global search (F302) in the same change — loading
   permissions alone would hide screens under the old keys.
2. **New screens for the new backend features:** Admin — delivery men (FE-39), assign/filter/print (FE-40), mark
   delivered + timeline (FE-41), vendor statements (FE-42), cash collections (FE-43), coupon audience (FE-46), rate titles
   (F411). Provider — returns (F223/F130), ratings (F224), own withdrawals (FE-43). App — receipt confirmation (FE-41),
   own withdrawals (FE-43), Tabby/Tamara (FE-44/45), coupon notices (FE-46).
3. **Product forms (F507–F510, F215):** keep image ids and call `DELETE …/images/{id}`; restore the price/stock fields.
   Provider-owned products have a single price and quantity in the API (Laravel parity, F216): remove the commented
   colour/size section rather than wiring it.

## Admin portal (`Ewan-Vue-Admin`)

| ID | verdict | evidence | fix if not fixed |
|---|---|---|---|
| F300 | NOT FIXED | `src/store/auth.ts:35` `setRolesSettings` never called → `src/utils/permissions.ts:4` always true | After login and on start call `admin_side_bar` + `get_my_permissions`, feed `setRolesSettings` (`src/views/auth/Login.vue:105`, `auth.ts:getProfile`) |
| F301 | PARTLY | `src/views/Home.vue:213-217` gated, but the check is always true (F300); `EwOpsAlerts.vue:118/130/152` | Load permissions (F300); use API keys `order`, `products`, `withdrawals` |
| F302 | NOT FIXED | `EwGlobalSearch.vue:105-169`; 403 → `/402` (`plugins/axios.ts:44`) | Quiet flag for 403 in global search; skip the redirect when set |
| F402 | FIXED | `components/ew/api.js:78` reads `messages`; `Deleter.vue:115` | — |
| F411 | NOT FIXED | no `rate_titles` screen | `views/company/rate-titles/{index,Form}.vue` + route + menu on `/api/dashboard/rate_titles` |
| F504 | NOT FIXED | `withdrawals/index.vue:300` toast only | On 404: clear the decision, `fetchData()`, `fetchCounts()` |
| F505 | NOT FIXED | `products/index.vue:548` sends `status` | Send `verification_status` |
| F506 | PARTLY | verify failure now an error toast (`index.vue:376`); reject `VeeForm` `:257` has no schema | Require `reject_reason` |
| F507 | NOT FIXED | `products/Form.vue:64-74` price/quantity/limit/offer commented; no features/size guide | Restore inputs and `product_details[i][…]` appends (`Form.vue:385-404`) |
| F508 | NOT FIXED | `Form.vue:479` keeps URLs only | Keep `{id,url}`; `DELETE products/images/{id}` |
| F509 | NOT FIXED | `getData()` (`Form.vue:437-488`) never loads colours/sizes | Call `get_sizes_colors_featuers()` after setting categories (`Form.vue:461`) |
| F510 | NOT FIXED | variants read-only (`Form.vue:443`); dead `feature/{id}/details/{id}` (`:510`) | Delete/stock actions on the real detail route; remove `:510` |
| F511 | NOT FIXED | `providers/requests.vue:49,114,227,286` dead routes | Remove the `requests` route (`router/index.ts:690`) or rebuild it on existing routes |
| F306 | NOT FIXED | `locales/en.json:2108`, `:2202` (+ ar) | Rewrite both texts |
| F313 | NOT FIXED | `plugins/axios.ts:44`; `router/index.ts:1166-1173` | Swap the paths and the pushes (`axios.ts`, `api.ts`) |
| F314 | NOT FIXED | `router/index.ts:1147-1152` | Delete the route and `views/profile/Provider.vue` |
| F316 | NOT FIXED | `notifications/Form.vue:27-28` clients only | Second picker on `providers_without_pagination`, merge into `user_ids` |
| F400 | NOT FIXED | = F300 | = F300 |
| F401 | NOT FIXED | `router/index.ts:61/72` swapped; FE keys `colors`, `sizes`, `sliders`, `cancel_reasons`, … | Use the API keys (`color.*`, `reject_reason.*`, …); un-swap 61/72 — together with F300 |
| F405 | NOT FIXED | `en.json:2584` (+ `:2622`) "stay linked" | "Deletion is refused while in use" (en/ar) |
| F408 | NOT FIXED | `districts/Form.vue:51-56` map removed | Polygon map (`components/Map.vue`), send `area[i][lat/lng]` |
| F418 | NOT FIXED | `ContentSections.vue:106` sorts one page | Fetch all pages before sorting |
| F421 | NOT FIXED | `CategoryForm.vue:341` `parent_id` only for `main` variant | Always `append("parent_id","")` when not `as_sub` |
| F422 | BACKEND → done in Z-01 | dashboard city list had no country / `country_id` filter | Z-01 adds both; FE: show the column + filter (`cities/index.vue:84`) |
| F501 | NOT FIXED | = F300 (`coupons/index.vue:154`, `rates/index.vue:122`) | = F300 |
| F502 | FIXED | = F402 | — |
| F512 | NOT FIXED | `providers/Show.vue:295` no `keyword` | Search input → `keyword` |
| F514 | NOT FIXED | `EwChangesTable.vue:22-25` text only | Thumbnails for media/size-guide fields |
| F515 | NOT FIXED | stats, `products_without_paginate`, `withdrawals/{id}`, `rates/{id}`, `delete_provider_category` unused | Add the screens/actions (e.g. withdrawal detail drawer) |
| F516 | NOT FIXED | no ban field/action in `users/index.vue`, `users/Show.vue` | Banned chip + reason; ban/unban action |
| F517 | NOT FIXED | `coupons/Form.vue` requires image/maxUses/perClient; `users/Form.vue:164`, `providers/Form.vue:230` avatar | `.notRequired()` |
| F518 | NOT FIXED | `orders/index.vue:221` single-date chip | Chip and dates only when both set |
| F519 | NOT FIXED | `WalletCard.vue:90` `.positive()` | `.min(1)` |
| FE-1 | NOT FIXED | `admin_side_bar`/`get_my_permissions` never called | = F300 |
| FE-26 | NOT FIXED | = F504 | = F504 |
| FE-32 | NOT FIXED | `sliders/index.vue:119-121`, `router/index.ts:405-426` `sliders.*` | `slider.*` |
| FE-35 | PARTLY | Deleter done (`api.js:78`); `minWalletApiBug` warning still in `web-settings/index.vue:21-23` | Remove the warning and its locale keys |
| FE-37 | PARTLY | 401 sign-out done (`axios.ts:52`, `api.ts:33`); six settings fields read-only (`web-settings/index.vue:130`) | Make `vat_percentage`, `shipping_on`, `shipping_price` editable; add email/ios_link/android_link |
| FE-38 | PARTLY | rating images done (`rates/index.vue:129`); Home lacks `exit_from_the_store`, daily hidden (`Home.vue:166-191`) | Add the row and daily earnings |
| FE-39 | NOT FIXED | no delivery men screen | CRUD on `/api/dashboard/delivery_agents` |
| FE-40 | NOT FIXED | no assign/filter/print | Batch assign, courier filter, QR sheet |
| FE-41 | NOT FIXED | `orders/Show.vue` no mark-delivered, timeline | Action + `EwOrderTimeline` |
| FE-42 | NOT FIXED | no vendor statements screen | List, statement, payout |
| FE-43 | NOT FIXED | no cash collections screen | Pending/record/correct/list |
| FE-46 | NOT FIXED | `coupons/Form.vue` no audience | Audience picker, user search, segments |

Backend added in Z-01 for F422: `GET dashboard/cities` items carry `country_id`, and `?country_id=` filters the list.

## Provider portal (`Ewan-Vue-Provider`)

| ID | verdict | evidence | fix if not fixed |
|---|---|---|---|
| F205 | NOT FIXED | `src/components/notifications/meta.js:7-12` TYPES lacks `client` → falls back to management, no link | Add `client` to TYPES in `meta.js` with link `/orders/show/{notify_id}` |
| F215 | NOT FIXED | `BaseFileMulti.vue:254-262` remove() local only; `Form.vue:466` maps saved images to bare URLs | Keep media ids in `Form.vue`; call `DELETE products/images/{id}` per removed saved image |
| F216 | NOT FIXED | `Form.vue:72-73` colour/size section commented out | Uncomment the `details[]` rows in `Form.vue`; send `details[i][color_id/size_id/price/quantity]` |
| F219 | NOT FIXED | `orderActions.js:10-28` ORDER_STEPS lacks `exit_from_the_store` | Add `exit_from_the_store: {next: in_the_way/ship, stop: provider_cancel/cancel}` |
| F223 | NOT FIXED | no returns route; nothing calls `return_orders` / `change_return_status` | New `views/company/returns/` list (`GET return_orders`) with accept/reject (`POST change_return_status/{item}`) + router entry |
| F417 | NOT FIXED | `OrderActionDialog.vue:19-20` free text only | Load `GET reject_reasons` into a select, "other" → textarea |
| F202 | FIXED | `Login.vue:92-96,124` shows the server message | — |
| F204 | NOT FIXED | `plugins/axios.ts:49-56` 403→/402, 402→/403, no login exception | Skip the redirects for the `login` request / `/auth/*` routes |
| F208 | NOT FIXED | `layouts/default/Navbar.vue:80-84` posts the language being left | Post the new language |
| F209 | NOT FIXED | `Login.vue:12,87-89` phone only | Add phone/e-mail toggle, send `email` |
| F210 | NOT FIXED | no calls to `delete_my_account`, `is_allow_notification`, `add_phone`, `count_of_values`, help pages | Add them to `views/profile/Account.vue` + help routes |
| F217 | NOT FIXED | `OwnProductsList.vue:74-80,113-116` edit/delete only | Add view link `/products/show/{id}` + `EwExportButton` |
| F220 | NOT FIXED | `orderActions.js:50-58` re-reads, returns afterSaveError | In the catch return `{ok:false, message}` (404 = not found) |
| F221 | NOT FIXED | `orders/index.vue:181-184` payOptions cash/card only | Add `{name: t("LABELS.wallet"), id: "wallet"}` |
| F224 | NOT FIXED | no ratings view; `my_rates` unused | New `views/company/ratings/index.vue` on `GET my_rates` + router/menu |
| F225 | NOT FIXED | same dialog as F417 | Same as F417 |
| F226 | NOT FIXED | `products/Show.vue:36-46,157-163,302-360` legacy accept/reject still present | Delete the block, modals and handlers |
| F229 | NOT FIXED | `Form.vue:397` always `/products/pending` | Go to pending only when `verification_status === "pending"` |
| FE-33 | NOT FIXED | `views/profile/Provider.vue:165-171` 10–23 digits | Use the per-code rule of `phone.js` (966→9, 20→10, else 8–15) |
| FE-34 | NOT FIXED | `Details.vue:161` no "under review"; `axios.ts:49-50` any 403 → /402 | On 403 with `is_ban`/`is_active:false` log out + message; "under review" notice after sign-up/login |
| FE-37 | FIXED | `axios.ts:43-47` 401 signs out; no code prefill | — (minor: a 401 on the login page stores lastPage `/auth/login`) |
| FE-38 | NOT FIXED | `orders/index.vue:108,140` pager ignores `meta` | Pass `meta.total`/`last_page` to `EwPager` and tab counts |
| FE-43 | NOT FIXED | no `GET provider/withdrawals` list; `meta.js` lacks `withdrawal` | "My withdrawal requests" view; `withdrawal` type linking to it |

F216: no front-end wiring needed — see "Work that belongs together" item 3.

## Client app (`Ewan-Flutter`)

| ID | verdict | evidence | fix if not fixed |
|---|---|---|---|
| F101 | NOT FIXED | `lib/view/auth/login/bloc/events.dart:19-21` e-mail mode sends neither | Send `"phone": loginWithEmail ? email.text : phone.text` (server reads an e-mail from `phone`) |
| F106 | NOT FIXED | `lib/view/products/common/drawer_widget.dart:55,57` colour/size/feature commented | Un-comment and send `color_ids`/`size_ids`/`features` |
| F109 | NOT FIXED | `lib/view/orders/view/single_order.dart:350`, `lib/view/cards/order_product_item.dart:53` finished only | `["delivered","finished"].contains(status)` |
| F111 | NOT FIXED | `order_product_item.dart:196` `rate == 0` guard; `add_review.dart:138` no half stars; `reviews/bloc/events.dart:23` `rate.toInt()` | Drop the guard, `allowHalfRating: true`, send a double |
| F113 | NOT FIXED | `lib/view/wallet/bloc/events.dart:10` sends the spaced display text | `accountNumber.text.replaceAll(" ", "")` |
| F130 | Vue Provider | = F223 (provider returns screen) | See F223 |
| F416 | NOT FIXED | `lib/view/orders/bloc/repository.dart:63` no `type` | `params: {"type": "client"}` |
| F102 | NOT FIXED | `lib/view/intro/splash_view.dart:39-50` never opens `stepperPages` | First install → push `NamedRoutes.i.stepperPages` |
| F103 | NOT FIXED | `lib/helper/extintions.dart:8` `[!@#$&*~]` vs server `[#?!@$%^&*-]` | Use the server's class |
| F105 | NOT FIXED | `lib/config/server_gate.dart:384-391` 401 keeps the user | On 401 clear `UserModel`/`Prefs["user_data"]`, push login |
| F110 | NOT FIXED | `lib/view/orders/common/order_item.dart:192` `provider_rejected` | `provider_reject` |
| F112 | NOT FIXED | `count_of_notification` parsed, never shown; no `delete_all_notifications` call | Badge on the tab (`nav_bar/view.dart`); "delete all" → `DELETE client/delete_all_notifications` |
| F115 | NOT FIXED | `lib/view/nav_bar/cart/view/payment.dart:92-97` failed/cancelled → confirmation | Push the order (or a payment-failed page) |
| F116 | NOT FIXED | `lib/view/nav_bar/cart/view/bill.dart:185-197` only pops | Relabel "Back to cart" and fix the sheet text |
| F117 | NOT FIXED | `lib/view/wallet/withdraw_wallet.dart:105`, `lib/view/wallet/components/btns_control_widget.dart:61` English literals | `LocaleKeys` + `.tr()`; show `state.msg` |
| F124 | NOT FIXED | `lib/blocs/count_of_values/bloc.dart:37` inverted | `if (!UserModel.instance.isAuth)` |
| F126 | NOT FIXED | `lib/view/reviews/views/add_review.dart:231-235` no rate check | Refuse `rate < 1` before sending |
| F127 | NOT FIXED | `bill.dart:169-172` notes not validated | Block a 1-character note (server 2–10000) |
| F419 | NOT FIXED | `lib/view/static_pages/view.dart:38-42` policy under "return policy" | Privacy-policy label |
| F420 | NOT FIXED | `lib/view/static_pages/pages/contact_us.dart`; `lib/models/contacts.dart:42-50` | Show phone/WhatsApp/address; add `snapchat`/`tiktok` |
| FE-23 | NOT FIXED | = F109 | = F109 |
| FE-36 | NOT FIXED | `lib/payments/go_sell/go_sell_service.dart:140` `source_id`; no `charge/check`; `lib/view/wallet/bloc/bloc.dart:52,66` FaildChargeState never emitted | Return `charge_id`; call `POST client/charge/check` first; emit `FaildChargeState` |
| FE-37 | PARTLY | no code prefill (`check_code/view.dart:213`); 401 not signed out | = F105 |
| FE-38 | PARTLY | paging + review images done; pushes ignore `notify_type` (`lib/config/firebase_notifications.dart:185`) | Route `notify_type` + `notify_id` to the order |
| FE-41 | NOT FIXED | no `can_confirm_receipt`/`delivery_agent`/`receipt_confirmed_at` | Confirm-receipt action (type or scan), courier + received-at |
| FE-43 | NOT FIXED | only `POST client/withdrawals` | "My withdrawal requests" (`GET client/withdrawals`) + `withdrawal` notice routing |
| FE-44 | NOT FIXED | pay types `card,cash,wallet` (`payment.dart:179`); `webview_flutter` commented | Tabby pay type, session → web view → confirm |
| FE-45 | NOT FIXED | no `tamara` | As FE-44 with `tamara` |
| FE-46 | NOT FIXED | `lib/view/notifications/components/notification_item.dart:99-105` no `coupon` routing | `notify_type == "coupon"` → `NamedRoutes.i.voucher` |
| Q04-N1 | NOT FIXED | `lib/payments/go_sell/go_sell_service.dart:19-24` secret keys still embedded (values not copied) | Remove the keys from the app; the OWNER must rotate both Tap keys (released builds contain them) and set `Tap__SecretKey` on the server only |
