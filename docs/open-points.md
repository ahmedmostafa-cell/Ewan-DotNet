# Open-points register

**Purpose.** The single list of every point the programme still owes, or has already settled: the 123 QC findings
(`docs/qc/`), the design escalations (backend design §4, §10 and rev 4 §4), every decision taken for the owner in a
story's verification record, the front-end handoffs that need front-end code, the items blocked on access, and the
deferred work. Every later story closes rows here.

**Closure rule.** By the last story of the programme (**Z-01**) every row is `closed` or `wont-fix`. **The last story may
not merge while any row is open.** The fence `tests/Ewan.UnitTests/OpenPoints/OpenPointsRegisterTests.cs`
(Trait `OPEN`, runs in CI) enforces it:

- every row has the seven columns, a known Kind, Status and Closing story, and a unique ID;
- a `closed` or `wont-fix` row has Evidence (a PR number, test name or file; for `wont-fix`, the recorded reason, e.g.
  "Laravel parity kept, …" or "front-end only, handoff FE-n delivered");
- no row is `open` whose Closing story is delivered: an `S-0NN`/`R-0N` story (all merged), a story in
  `tests/Ewan.ContractTests/active-stories.txt`, or a Q/F/Z story named in **Delivered stories** below;
- once **Z-01** is delivered, no row at all may be open;
- the status counts below match the rows (every planned story, the merged stories as one line, the total; a stale
  table makes the fence print the expected one).

**When a story ships:** set its rows to `closed` (or `wont-fix` with the reason) with Evidence, add the story to
**Delivered stories**, and update the counts.

Delivered stories: Q-01, Q-02, Q-03, Q-04, Q-05, Q-06, F-01, F-02, F-03, F-04, F-05, F-06, F-07, F-08

**Closing stories.** Q-01 phone digit rules · Q-02 provider access and scoping · Q-03 small backend fixes · Q-04 money
correctness · **Q-05 further backend fixes** — added because Q-03 would have become too large: the backend bugs, gaps
and Laravel-parity decisions QC and the stories left that fit no other story; split in two (Q-05 decision 1): Q-05 staff,
authentication and dashboard rows, **Q-06** the app-facing rows (lists, pushes, store pages, returns, statistics) · F-01 … F-08 per
`docs/superpowers/specs/2026-12-04-ewan-rev4-direction-change.md` §3 (F-01 delivery men CRUD, F-02 assign/print, F-03
receipt confirmation, F-04 accountant statement, F-05 wallet/cash ledger, F-06 Tabby, F-07 Tamara, F-08 targeted
coupons) · Z-01 final closing story (front-end-only findings closed through a consolidated handoff, front-end
confirmations, deferred and doc-only items). Rows already closed by a merged story name that story (S-0NN, R-0N).

**Front-end findings.** A QC finding whose fix is front-end only is assigned to Z-01: the backend side is done, and
Z-01 closes it as `wont-fix` with "front-end only, handoff FE-n delivered" once the consolidated handoff exists, or as
`closed` when the front-end team confirms the fix. A finding marked "both" is assigned to the story that does the
backend part. `fe-handoff` rows (FE-1, FE-23, FE-26, FE-32, FE-33, FE-34, FE-35, FE-36, FE-37, FE-38, FE-39, FE-40, FE-41, FE-42, FE-43, FE-44, FE-45, FE-46) close when the front-end team confirms.

**Kinds.** bug · gap · design · escalation · blocked-access · fe-handoff · deferred. **Statuses.** open · closed · wont-fix.

**Decisions.** The owner delegated every decision on 2026-12-09 ("take every decision by your recommendation"). The
decisions the stories recorded for the owner are therefore closed rows (`DEC-*`), unless the decision itself leaves
follow-up work, which is an open row in the story that will do it.

## Status counts per closing story

| Closing story | open | closed | wont-fix | total |
|---|---|---|---|---|
| Q-01 | 0 | 3 | 0 | 3 |
| Q-02 | 0 | 7 | 0 | 7 |
| Q-03 | 0 | 13 | 0 | 13 |
| Q-04 | 0 | 7 | 0 | 7 |
| Q-05 | 0 | 12 | 0 | 12 |
| Q-06 | 0 | 12 | 0 | 12 |
| F-01 | 0 | 1 | 0 | 1 |
| F-02 | 0 | 2 | 0 | 2 |
| F-03 | 0 | 3 | 0 | 3 |
| F-04 | 0 | 4 | 0 | 4 |
| F-05 | 0 | 4 | 0 | 4 |
| F-06 | 0 | 2 | 0 | 2 |
| F-07 | 0 | 2 | 0 | 2 |
| F-08 | 0 | 2 | 0 | 2 |
| Z-01 | 92 | 2 | 0 | 94 |
| Merged S-0NN / R-0N | 0 | 46 | 7 | 53 |
| Total | 92 | 122 | 7 | 221 |

## Register

| ID | Source | Summary | Kind | Closing story | Status | Evidence |
|---|---|---|---|---|---|---|
| F100 | QC High (CA2) | `GET /api/v2/client/products/{id}` missing, so product details never opened in the `release` app | gap | S-055 | closed | S-055 Q2, PR #60: route in `ClientCatalogEndpoints.cs`; `AppJourneyTests.A_new_client_buys_the_store_delivers_and_the_client_rates_it`; FE-31 |
| F114 | QC High (CA2, CA3) | Card payments and wallet top-ups trust the Tap id without verifying with Tap (= E1) | escalation | Q-04 | closed | Q-04 PR #66, decisions 1–4: Tap verification behind `Tap:SecretKey` (`TapGateway`, `TapLookup`); `CheckoutEndpointTests.With_the_tap_key_set_a_card_payment_pays_only_for_a_captured_charge_of_its_amount`, `WalletEndpointTests.With_the_tap_key_set_a_top_up_credits_only_a_captured_charge_of_that_amount`, `TapVerificationTests`; FE-36 |
| F200 | QC High (PP1) | Provider reset-password `check_code` requires 10–23 digits; 9-digit Saudi numbers refused | bug | Q-01 | closed | Q-01, PR #63: country digit count (sign-up rule); `PhoneDigitRuleTests.Provider_password_reset_finishes_for_a_nine_digit_saudi_phone`, `…Provider_check_code_refuses_a_phone_off_the_countrys_digit_count`; delta `deltas/Q-01.json` |
| F201 | QC High (PP1) | A client account signing in to the provider portal can complete provider registration and becomes a provider | bug | Q-02 | closed | Q-02, PR #64: provider login refuses non-provider accounts (200 `status: fail`, `not_provider_account`), step 2 answers 403; `ProviderAccessTests.A_client_account_is_refused_by_the_provider_portal_and_cannot_open_a_store`; FE-34 |
| F214 | QC High (PP2) | Provider `products/{id}` looks the id up as an unscoped store listing: wrong product or another store's listing | bug | Q-02 | closed | Q-02, PR #64: `{id}` is the product id, answered with the store's own listing (404 otherwise); `ProviderAccessTests.Provider_product_details_take_the_product_id_and_show_only_the_stores_own_listing`; FE-34 |
| F300 | QC High (AD2, RB) | Admin portal has no role-aware UI; FE permission keys differ from the API keys (= F400, F501; FE-1 optional improvement) | gap | Z-01 | open | |
| F301 | QC High (AD1, RB) | Home calls products/orders/withdrawals for every role, so the accountant and custom roles bounce to access denied | bug | Z-01 | open | |
| F303 | QC High (AD6) | Accountant cannot open the Clients/Providers lists: their country/city filters need `countries.index` / `cities.index` (backend: lookups for staff) | bug | F-04 | closed | F-04 PR #72 (decision 5): the lookups behind the Clients/Providers filters (`countries_without_pagination`, `country/{id}/cities`, `cities_without_pagination`, `city/{id}/districts`, `districts_without_pagination`, `category_tree`) are staff routes; `VendorStatementTests.Staff_without_the_accounting_keys_are_refused_and_every_staff_member_reads_the_lookups` |
| F410 | QC High (AD3) | Admin Sliders screen failed: S-021 not ported (= F315) | gap | S-021 | closed | S-021 PR #59: `SliderEndpoints.cs` (v1 CRUD, V2 store/update); `SliderEndpointTests`; FE-32 |
| F500 | QC High (AD5, AD6, AD7) | Background calls the accountant may not make (filters, Home alerts, search) answer 403 and push it to access denied | bug | F-04 | closed | F-04 PR #72 (decision 5): backend part = staff lookups; calls to routes the role has no key for (Home verification alert, product search) stay 403 — FE-42 lists the calls the front end must skip without the key |
| F101 | QC Medium (CA1) | Client e-mail login sends neither e-mail nor phone, so it always fails | bug | Z-01 | open | |
| F104 | QC Medium (CA1) | Client phone change and contact form require 10–23 digits; 9-digit Saudi numbers refused | bug | Q-01 | closed | Q-01, PR #63: phone change takes `phone_number_by_country`, contact 8–23; `PhoneDigitRuleTests.Phone_change_accepts_a_nine_digit_saudi_phone`, `…Contact_accepts_a_nine_digit_saudi_phone_and_keeps_the_8_to_23_bound`; FE-33 |
| F106 | QC Medium (CA2) | Client product list: colour/size/feature filters commented out | gap | Z-01 | open | |
| F107 | QC Medium (CA2) | Page 2+ of a filtered product list drops the filters (`links.next` carries only `page`) | bug | Q-03 | closed | Q-03 PR #65, decision 1: `PageUrl` in `LaravelPaginator.cs` keeps the query on every paginated list; `SmallFixesTests.Page_two_of_a_filtered_product_list_keeps_the_filters`, `PageUrlTests` |
| F108 | QC Medium (CA3) | My Orders and Notifications never load page 2 (orders send no next link; `linkss` typo) | bug | Q-06 | closed | Q-06 PR #68, decision 1: `client/orders` adds `links`, `meta` and a `linkss` copy; notifications add `linkss` (FE-38) |
| F109 | QC Medium (CA3) | Return/Rate shown only for finished orders; FE-23 allows returns once delivered | bug | Z-01 | open | |
| F111 | QC Medium (CA3) | No re-rating and half stars disabled (FE-24) | gap | Z-01 | open | |
| F113 | QC Medium (CA3) | Withdrawal account number sent with display spaces, exceeds the server's 18 characters | bug | Z-01 | open | |
| F120 | QC Medium (CA2) | Cart coupon preview accepts inactive or expired codes; refused only at checkout | design | S-041 | wont-fix | Laravel parity kept: S-041 decision 4 (PR #45), preview applies any existing code; checkout refuses it (`CheckoutEndpointTests.Refusals_come_in_Laravels_order`) |
| F129 | QC Medium (CA3) | Top-up limits checked only after Tap has charged the card: charged but not credited | bug | Q-04 | closed | Q-04 PR #66, decision 5: `POST {client,provider}/charge/check` (approved addition) before the charge; out-of-limit money kept unallocated for review; `WalletEndpointTests.Top_up_limits_are_checked_before_the_card_is_charged_and_money_taken_past_them_is_kept`; FE-36 |
| F130 | QC Medium (CA3) | Provider portal has no screen to accept or reject returns (= F223) | gap | Z-01 | open | |
| F203 | QC Medium (PP1) | A provider banned or deactivated while signed in keeps working until logout | design | Q-02 | closed | Q-02, PR #64: `auth:api` refuses inactive/banned clients and providers with login's 403 body (logout exempt); staff already refused per request (R-03 gate); `ProviderAccessTests.A_provider_or_client_banned_or_deactivated_while_signed_in_is_refused_on_the_next_request`, `LaravelAuthTests.Auth_api_filter_refuses_inactive_and_banned_app_accounts_except_on_sign_out`; FE-34 |
| F205 | QC Medium (PP1) | Provider notifications for new orders, cancellations and returns show as "Management" with no link | bug | Z-01 | open | |
| F206 | QC Medium (PP1) | Provider cannot see their withdrawal requests, statuses or reject reasons | gap | F-05 | closed | F-05 PR #73 (decision 6): `GET provider/withdrawals` (and `client/withdrawals`) lists the account's own requests with status and reject reason; `CashCollectionTests.A_requester_sees_its_own_withdrawals_and_is_told_of_each_decision` |
| F212 | QC Medium (PP1) | Provider sign-up wants a 9-digit store phone, Profile › Store wants 10–23 digits | bug | Q-01 | closed | Q-01, PR #63: store phone takes the country digit count, as sign-up step 2; `PhoneDigitRuleTests.Store_phone_takes_the_digit_count_of_the_phone_code_in_effect`; Vue form check in FE-33 |
| F215 | QC Medium (PP2) | Removing a saved image on provider Edit product is not saved (the image delete route of S-034 is never called) | bug | Z-01 | open | |
| F216 | QC Medium (PP2) | Provider product form has no colour/size/feature variants | gap | Z-01 | open | |
| F218 | QC Medium (PP2) | `GET own_products/{id}` not limited to the owner: the edit form loads another store's product | design | Q-02 | closed | Q-02, PR #64: V1 and V2 show only the store's own product (404 otherwise); `ProviderAccessTests.The_own_product_edit_form_loads_only_the_stores_own_products` |
| F219 | QC Medium (PP2) | Orders in `exit_from_the_store` show no action buttons although the API allows the next steps | bug | Z-01 | open | |
| F223 | QC Medium (PP2) | Provider portal has no returns list or return decision | gap | Z-01 | open | |
| F302 | QC Medium (AD1) | Admin global search queries every group; a 403 on one group navigates to access denied | bug | Z-01 | open | |
| F304 | QC Medium (AD1) | Accountant cannot open their own Profile: the phone-code picker needs `countries.index` (backend: lookups for staff) | bug | F-04 | closed | F-04 PR #72 (decision 5): `countries_without_pagination` is a staff route for the profile phone-code picker (the paginated `countries` list stays the Countries screen, `countries.index`); the picker switch is in FE-42 |
| F305 | QC Medium (AD1) | A deactivated staff member or an app token gets 403 everywhere, logout included, and is stuck | bug | Q-05 | closed | Q-05 PR #67, decision 2: logout is catalogued `authenticated` (any valid token signs out); an account that is not active, unbanned staff gets 401 from `DashboardGate` (the dashboard signs out); staff without the permission keep the 403 page; FE-37 |
| F307 | QC Medium (AD2) | Permissions form offers Laravel-era route names: UI-created permissions grant nothing, editing a seeded one breaks it | bug | Q-05 | closed | Q-05 PR #67, decision 3: `PermissionNames.Resolve` turns the form's Laravel-era names (`slider/.GET`, `client/*/.PUT`, `cashout-requests/*/accept/.POST`) into the catalog key they meant; store and update save the key; any other name is 422 `exists`; FE-37 |
| F310 | QC Medium (AD1) | Admin profile save requires an e-mail ending in `@letters.com`; seeded `@ewan.test` staff cannot save | design | Q-05 | closed | Q-05 PR #67, decision 5: profile e-mail rule required, email, unique (any valid address, `@ewan.test` included) |
| F312 | QC Medium (AD1) | The 60-requests-per-minute limit answers 403, which looks like access denied | design | S-010 | wont-fix | Laravel parity kept: 429 answers 403 as Laravel's handler did (design §12 R2-7, S-008/S-010); the apps rely on the status. Decision recorded under the owner's 2026-12-09 delegation |
| F402 | QC Medium (AD3) | A refused in-use delete shows an empty "Sorry!" pop-up: API sends `messages`, dialog reads `message` (= F502) | bug | Z-01 | open | |
| F406 | QC Medium (AD4) | `min_provider_wallet` rule is `max:0`, so any positive minimum is refused | bug | Q-03 | closed | Q-03 PR #65, decision 2: `between:-1000000,1000000` (`SettingFeatures.MinProviderWalletRule`); `SmallFixesTests.A_positive_minimum_store_wallet_saves_and_absurd_values_are_still_refused`; FE-35 |
| F407 | QC Medium (AD4) | VAT, shipping mode/price, contact e-mail and app-store links cannot be edited from the dashboard | gap | Q-05 | closed | Q-05 PR #67, decision 7: `settings` validates and saves `vat_percentage` (0–100), `shipping_on` (distance/city), `shipping_price` (≥0), `email`, `ios_link`, `android_link`; FE-37 (the Vue settings form adds the fields) |
| F411 | QC Medium (AD3) | Rate titles have a backend but no admin screen | gap | Z-01 | open | |
| F412 | QC Medium (AD3) | Deleting a main category has no in-use guard: sub-categories become main, products keep the link | bug | Q-03 | closed | Q-03 PR #65, decision 3: 422 `dashboard.messages.category_in_use` (`DestroyCategory`); `SmallFixesTests.A_category_with_sub_categories_or_products_is_not_deleted`; FE-35 |
| F415 | QC Medium (AD3) | Category flag `provider_add_product` is stored but never read | gap | Q-05 | closed | Q-05 PR #67, decision 8: own-product store/update accept only a category with `provider_add_product` (422 `category_ids.*` otherwise); `provider/categories` lists stay unfiltered (the portal's lists read them) |
| F416 | QC Medium (CA3) | Client cancel dialog loads reasons without a type, so provider reasons show too | bug | Z-01 | open | |
| F417 | QC Medium (PP2) | Provider reject dialog is free text and never offers the dashboard's provider reasons | gap | Z-01 | open | |
| F504 | QC Medium (AD7) | Two staff accept the same withdrawal: the second gets a toast but the list does not reload (FE-26) | bug | Z-01 | open | |
| F505 | QC Medium (AD5) | Legacy `/products` list sends `status=`, which the API ignores | bug | Z-01 | open | |
| F507 | QC Medium (AD5) | Admin product form has no price, offer, stock, limit, features or size-guide fields | gap | Z-01 | open | |
| F508 | QC Medium (AD5) | Removing an existing image in the admin edit form only hides it | bug | Z-01 | open | |
| F511 | QC Medium (AD6) | `/providers/requests` calls routes .NET lacks and lists every provider | bug | Z-01 | open | |
| F102 | QC Low (CA1) | Main-category stepper is never opened | gap | Z-01 | open | |
| F103 | QC Low (CA1) | App and server password rules use different special characters | design | Z-01 | open | |
| F105 | QC Low (CA1) | On a 401 the app shows Login but keeps the stored user | design | Z-01 | open | |
| F110 | QC Low (CA3) | App checks misspelt `provider_rejected`, so Repeat Order is missing on store-rejected orders | bug | Z-01 | open | |
| F112 | QC Low (CA1, CA3) | No unread badge and no "delete all" for notifications | gap | Z-01 | open | |
| F115 | QC Low (CA2) | A failed or cancelled Tap payment still shows the Confirmation screen | bug | Z-01 | open | |
| F116 | QC Low (CA2) | "Cancel the order" on the Bill screen only navigates back | design | Z-01 | open | |
| F117 | QC Low (CA3) | Some app toasts are hard-coded in English | bug | Z-01 | open | |
| F118 | QC Low (CA2) | Review `images` print as an object keyed "1","2"… (checked: `ClientCatalogEndpoints.RatingImages` still does), which broke the reviews screen | bug | Q-06 | closed | Q-06 PR #68, decision 2: review `images` print as a list |
| F119 | QC Low (CA3) | Tapping a push always opens Notifications; the .NET push has no `notify_type`, so order screens do not refresh | design | Q-06 | closed | Q-06 PR #68, decision 3: every push carries `notify_type`, `notify_status`, `notify_id` in its FCM data |
| F121 | QC Low (CA1) | Social login: UI commented out, route not in .NET | gap | S-026 | wont-fix | Out of scope by design: backend design §11 and review R1-12 ("social login dropped"); the app's UI is commented out |
| F122 | QC Low (CA1) | `POST contributor/fcm_update` not in .NET (fails silently) | gap | Q-03 | closed | Q-03 PR #65, decision 4: approved addition `POST /api/contributor/fcm_update` (owner S-027); `SmallFixesTests.The_apps_push_token_refresh_is_recorded_for_the_signed_in_account` |
| F123 | QC Low (CA1) | Login and OTP need a push token, so the emulator must have Google Play | design | S-026 | wont-fix | Laravel parity kept: `device_token` is required on login/verify (S-026 goldens, PR #30); a test-environment note, not a defect. Decision recorded under the owner's 2026-12-09 delegation |
| F124 | QC Low (CA1) | Guest cart badge always 0 (inverted guest-token condition) | bug | Z-01 | open | |
| F125 | QC Low (CA2) | Free-shipping threshold shown in the cart is not applied at checkout (E-43a) | bug | Q-04 | closed | Q-04 PR #66, decision 6: one rule `OrderMath.FreeShipping` via `CartHandlers.FreeShippingAsync` for cart and checkout; `CheckoutEndpointTests.Checkout_charges_the_shipping_the_cart_showed_free_from_the_threshold`, `MoneyCorrectnessTests` |
| F126 | QC Low (CA3) | A 0-star review gets a late server error | bug | Z-01 | open | |
| F127 | QC Low (CA2) | A 1-character checkout note gets a late server error | bug | Z-01 | open | |
| F128 | QC Low (CA2) | `providers/{id}` answers `user_id` 0 / `store_name` null; the app crashes on a store category without sub-category | bug | Q-06 | closed | Q-06 PR #68, decision 4: store details print the store id and name; `get_categories?provider_id` omits mains without a linked sub-category |
| F202 | QC Low (PP1) | Staff sign-in on the provider portal shows a generic "Sign-in failed" | bug | Z-01 | open | |
| F204 | QC Low (PP1) | Provider sign-in errors (402/403) flash the error pages | design | Z-01 | open | |
| F207 | QC Low (PP1) | No provider notification on withdrawal accept/reject | gap | F-05 | closed | F-05 PR #73 (decision 7): accepting or rejecting writes a `WithdrawalStatusNotification` and pushes it in the requester's locale (reason included); a failed acceptance tells no one; same test |
| F208 | QC Low (PP1) | Provider language switch saves the language being left | bug | Z-01 | open | |
| F209 | QC Low (PP1) | Provider login takes a phone only, though the API accepts e-mail | design | Z-01 | open | |
| F210 | QC Low (PP1) | No provider screens for delete account, notification toggle, extra phone, counters, help pages | gap | Z-01 | open | |
| F211 | QC Low (PP1) | Provider "unread" notifications are tracked per browser | design | S-051 | wont-fix | Laravel parity kept: S-051 decision 1 (PR #55), opening the list marks every notification read; FE-27 |
| F213 | QC Low (PP1) | "Pending changes" refusal on product edit is English-only | design | Q-03 | closed | Q-03 PR #65, decision 5: key `dashboard.verification.pending_changes_first` (en/ar); `LocalizationCoverageTests` |
| F217 | QC Low (PP2) | Provider product lists have no "view details" action and no export | gap | Z-01 | open | |
| F220 | QC Low (PP2) | A stale second Accept says "saved, but the server reported an error" instead of not found | bug | Z-01 | open | |
| F221 | QC Low (PP2) | Provider orders Payment filter has no Wallet option | bug | Z-01 | open | |
| F222 | QC Low (PP2) | Order timeline marks only "pending" as done (= E8, E-45b) | design | F-03 | closed | F-03 PR #71: the timeline marks done every step the order's history holds, whoever made it (decision 6); `ReceiptConfirmationTests.The_timeline_marks_every_step_the_order_went_through_whoever_made_it` |
| F224 | QC Low (PP2) | No provider ratings screen | gap | Z-01 | open | |
| F225 | QC Low (PP2) | Provider reject/cancel dialogs are free text only | gap | Z-01 | open | |
| F226 | QC Low (PP2) | Dead accept/reject buttons on the provider product page call a missing route | design | Z-01 | open | |
| F227 | QC Low (PP2) | Provider orders list has no total: tabs show "15+", pager is previous/next only | design | Q-06 | closed | Q-06 PR #68, decision 5: `provider/orders` adds `links` and `meta` (total, last page) |
| F228 | QC Low (PP1) | A provider withdrawal request notifies no staff | design | F-05 | closed | F-05 PR #73 (decision 8): a provider's request notifies every staff account like a client's; same test |
| F229 | QC Low (PP2) | Every provider product save lands on "Pending review" | design | Z-01 | open | |
| F306 | QC Low (AD2) | Stale help texts on the Roles page and the category delete confirmation | design | Z-01 | open | |
| F308 | QC Low (AD2) | Raw translation keys or Arabic text in the English UI (≈ F403) | design | Q-03 | closed | Q-03 PR #65, decision 5 (instances listed in `specs/Q03-small-fixes/spec.md`); `LocalizationCoverageTests`, `SmallFixesTests.English_answers_are_english_and_arabic_answers_stay_arabic` |
| F309 | QC Low (AD2) | A role can never be deleted, even an unused one (Laravel's always-true check kept) | design | Q-05 | closed | Q-05 PR #67, decision 4: `DeleteRole` deletes a role no manager holds (its permission links go with it); a held role keeps Laravel's 422 `has_users` answer |
| F311 | QC Low (AD1) | Notification show/read/delete accept any staff member's notification (FE-28 says own only) | bug | Q-02 | closed | Q-02, PR #64: own notification only (404 otherwise); `ProviderAccessTests.A_staff_member_shows_reads_and_deletes_only_their_own_notifications` |
| F313 | QC Low (AD1) | Error-page URLs swapped (`/402` and `/403`) | design | Z-01 | open | |
| F314 | QC Low (AD1) | `/profile/provider` is a dead URL-only page | gap | Z-01 | open | |
| F315 | QC Low (RB) | = F410 sliders, seen in the role matrix | gap | S-021 | closed | Same fix as F410: S-021 PR #59, `SliderEndpointTests` |
| F316 | QC Low (AD1) | "Selected users" in Send notification lists clients only | design | Z-01 | open | |
| F317 | QC Low (AD2) | For superadmin `get_my_permissions` answers 422 and `admin_side_bar` answers `[]` | design | Q-05 | closed | Q-05 PR #67, decision 6: the superadmin holds every permission: `get_my_permissions`, `get_my_control_permissions` and `admin_side_bar` list them all (`StaffHandlers.PermissionsOfAsync`) |
| F318 | QC Low (AD1) | Orders in `exit_from_the_store` are counted nowhere on Home | design | Q-06 | closed | Q-06 PR #68, decision 6: Home statistics add an `exit_from_the_store_orders` row |
| F400 | QC (AD3) | = F300, no role-aware UI (reference-data screens) | gap | Z-01 | open | |
| F401 | QC Low (AD3) | Route permission keys differ from the API keys; cancel-reason add/edit keys swapped | design | Z-01 | open | |
| F403 | QC Low (AD3) | English "something went wrong" text is Arabic (= F503) | bug | Q-03 | closed | Q-03 PR #65, decision 5: en `dashboard.messages` translated; `SmallFixesTests.English_answers_are_english_and_arabic_answers_stay_arabic` |
| F404 | QC Low (AD4) | Raw translation keys as toasts (`dashboard/api.update.fail`, settings save) | bug | Q-03 | closed | Q-03 PR #65, decision 5: missing keys added in both languages; `LocalizationCoverageTests.Every_key_the_api_answers_has_an_english_and_an_arabic_line`, `SmallFixesTests.A_positive_minimum_store_wallet_saves_and_absurd_values_are_still_refused` |
| F405 | QC Low (AD3) | Country delete confirmation still says cities stay linked | bug | Z-01 | open | |
| F408 | QC Low (AD3) | District form has no map/polygon area | gap | Z-01 | open | |
| F409 | QC Low (AD3) | The form allows whole digit counts only, so FE-3's 9.5 rounding is unreachable from the UI | design | S-016 | wont-fix | Not a defect: FE-3 rounding is the backend's guard for other callers (S-016, PR #21); whole digit counts are the intended UI. Decision recorded under the owner's 2026-12-09 delegation |
| F413 | QC Low (AD3) | Category search is `(level AND name) OR description` | bug | Q-03 | closed | Q-03 PR #65, decision 6: `level AND (name OR desc)`; `SmallFixesTests.The_sub_category_search_stays_inside_its_parent`; FE-35 |
| F414 | QC Low (AD3) | Feature search matches the whole name only | bug | Q-03 | closed | Q-03 PR #65, decision 7: `%keyword%`; `SmallFixesTests.The_feature_search_matches_part_of_a_name` |
| F418 | QC Low (AD4) | Content lists sort by ordering only within the page | design | Z-01 | open | |
| F419 | QC Low (CA1) | App shows Privacy under a menu item labelled "Return policy" | bug | Z-01 | open | |
| F420 | QC Low (CA1) | App Contact Us ignores phone, WhatsApp, address and Snapchat/TikTok | gap | Z-01 | open | |
| F421 | QC Low (AD3) | Switching a sub-category to main fails with the colour/size error | bug | Z-01 | open | |
| F422 | QC Low (AD3) | Cities list has no country column or filter | design | Z-01 | open | |
| F501 | QC Medium (AD5, AD6, AD7) | = F300: buttons shown to every role, refusal only after the click | gap | Z-01 | open | |
| F502 | QC Medium (AD7) | = F402: empty delete pop-up on refused order/coupon deletes | bug | Z-01 | open | |
| F503 | QC Low (AD7) | = F403 (orders/finance messages) | bug | Q-03 | closed | Q-03 PR #65, decision 5: handler texts from `api.errors.*` per language (`LaravelErrors`); `LocalizationCoverageTests.Error_answers_follow_the_request_language`, `SmallFixesTests.English_answers_are_english_and_arabic_answers_stay_arabic` |
| F506 | QC Low (AD5) | Legacy list: a failed Verify shows a success toast; Reject has no required reason | bug | Z-01 | open | |
| F509 | QC Low (AD5) | Edit product: colour/size options empty until a category is re-ticked | bug | Z-01 | open | |
| F510 | QC Low (AD5) | No UI to delete a variant or add stock; dead call targets `feature/{id}/details/{id}` | gap | Z-01 | open | |
| F512 | QC Low (AD6) | Provider page's Products tab has no search (FE-12 fix unused) | gap | Z-01 | open | |
| F513 | QC Low (AD5) | Verify/reject success messages are English-only | design | Q-03 | closed | Q-03 PR #65, decision 5: keys `dashboard.verification.{product_verified,product_rejected,update_verified,update_rejected,apply_failed}`; `SmallFixesTests.English_answers_are_english_and_arabic_answers_stay_arabic` |
| F514 | QC Low (AD5) | Image and size-guide changes show as URL text, not thumbnails | design | Z-01 | open | |
| F515 | QC Low (AD5, AD6, AD7) | Products-area and other backend features have no UI (stats, `products_without_paginate`, `withdrawals/{id}`, …) | gap | Z-01 | open | |
| F516 | QC Low (AD6) | Banned clients are not marked; no ban/unban action | gap | Z-01 | open | |
| F517 | QC Low (AD6, AD7) | Forms require fields the API treats as optional | design | Z-01 | open | |
| F518 | QC Low (AD7) | A single date shows as an active filter on Orders, though dates filter only in pairs | design | Z-01 | open | |
| F519 | QC Low (AD6) | Wallet transfer accepts 0 < amount < 1; the API requires at least 1 | design | Z-01 | open | |
| E1 | Design §4 (escalation) | Verify Tap payments server-side (`is_payment`, `charge`); today captures are only flagged `needs_review` (= F114) | escalation | Q-04 | closed | Q-04 PR #66, decisions 1–4 (= F114): verified when the key is set, trusted + `needs_review` + logged when not; `TapVerificationTests`, Q04 facts in `CheckoutEndpointTests` / `WalletEndpointTests` |
| E2 | Design §4 (escalation) | Multi-store checkout charged/notified only the last split order | escalation | S-043 | closed | S-043 decisions 1–4 (PR #47): one checkout, wallet pays the total, every provider notified; `CheckoutEndpointTests.A_multi_store_checkout_is_one_projection_paid_once_from_the_wallet` |
| E3 | Design §4 (escalation) | Return refund with coupon computed as coupon % of price (S-047, ported as-is) | escalation | Q-04 | closed | Q-04 PR #66, decision 7: credit = line price − its share of the order's coupon discount, capped by captured money (`OrderMath.ReturnCredit`); `ReturnEndpointTests.A_returned_line_gives_back_what_the_client_paid_for_it_after_the_coupon`, `MoneyCorrectnessTests` worked examples |
| E4 | Design §4 (escalation) | Fine-grained admin permission enforcement | escalation | R-03 | closed | R-03 PR #19: `DashboardAuthorizationTests`, `DashboardAuthorizationFilterTests`; FE-1 |
| E5 | Design §4 (escalation) | Fixed OTP `1111` and codes returned in responses (`dev_message`, `data.code`) when SMS is off (R-08, S-026) | escalation | Q-05 | closed | Q-05 PR #67, decision 9: `OtpCodes` makes every code (random 1111–9999, or `Otp:FixedCode` outside Production); the stored code is the sent code; `dev_message`/`data.code` keys stay but are null unless `Otp:ExposeCodes` (default: everywhere but Production); runbook; FE-37 |
| E6 | Design §4 (escalation) | Self-registered providers go live without admin approval | escalation | Q-02 | closed | Q-02 decision 6, PR #64: step 2's first completion leaves the account inactive until the admin sets `is_active` (existing provider form); client store lists, search and page skip inactive/banned stores; no migration; `ProviderAccessTests.A_self_registered_store_stays_hidden_and_signed_out_until_an_admin_activates_it`; FE-34 |
| E7 | Design §4 (escalation) | Never-expiring tokens (JWT ttl null) | escalation | Q-05 | closed | Q-05 PR #67, decision 10: tokens carry `exp` = iat + `Laravel:JwtTtlMinutes` (default 43,200 = 30 days); Laravel-era tokens without `exp` expire one lifetime after `iat`; revocations expire with the token; runbook; FE-37 |
| E8 | Design §4 (escalation); S-045 E-45b | Order-status history records only `pending`; provider steps never marked (= F222) | escalation | F-03 | closed | F-03 PR #71: the timeline marks done every step the order's history holds, whoever made it (decision 6); `ReceiptConfirmationTests.The_timeline_marks_every_step_the_order_went_through_whoever_made_it` |
| E9 | Design §4 (escalation) | Cancelling an unpaid card order credited the wallet | escalation | S-044 | closed | S-044 decision 4 (PR #48), `OrderMoney` refunds captured money only; `ClientOrderListEndpointTests.Cancelling_returns_the_stock_and_refunds_only_what_was_captured` |
| E-45a | S-045 verification record | Store name empty in the provider-status push body (as Laravel) | escalation | Q-06 | closed | Q-06 PR #68, decision 7: order and return push texts name the store |
| DES10-A | Design §10 A | D25 storage mechanism | design | R-05 | closed | Decided 2026-12-04; superseded by rev 4 (no coexistence); R-05 D4 (PR #61): uploads on a volume served at `/storage/*` |
| DES10-C | Design §10 C | Production schema export for D4 | design | R-01 | wont-fix | Superseded: rev 4 §2 replaced D4 with a new schema (R-01, PR #17) and no production data is used |
| DES10-D | Design §10 D | Does a provider mobile app exist? (39 provider routes have no caller) | design | Z-01 | closed | Decided in design §10 D: the routes are ported anyway (route-story-manifest.md); no backend work depends on the answer |
| DES10-E | Design §10 E | Installed Flutter build versions in the stores | design | Z-01 | closed | Rev 4 §1: Ewan is not in production and has no real users; the `release` build is the target (S-055 Q2 serves its v2 alias) |
| REV4-2 | Rev 4 §4 item 2 | Targeted coupons still wanted? | design | F-08 | closed | Answered yes by the owner 2026-12-04 (rev 4 §4); the work itself is F-08 |
| REV4-3 | Rev 4 §4 item 3 | Print sheet: who prints? | design | F-02 | closed | Answered 2026-12-04 (rev 4 §4): the backend provides the data, the admin page prints it; done in F-02 PR #70 (`GET dashboard/delivery_agents/{id}/sheet`, FE-40) |
| BA-01 | Rev 4 §4 item 4; design §10 B | Railway access for the dev-server deploy | blocked-access | R-05 | closed | Built behind config + runbook: `docs/deploy/README.md` "Dev server on Railway" and settings table (R-05, PR #61); the deploy itself waits only on the owner's access |
| BA-02 | `docs/deploy/README.md` "Waiting on the owner" | Firebase service-account credentials (push) | blocked-access | R-05 | closed | Built behind config: `Laravel__FirebaseCredentials` (settings table; `HostCommands` warns when empty; push failures never fail a request, S-055 Q3) — R-05 PR #61 |
| BA-03 | `docs/deploy/README.md` "Waiting on the owner" | OurSMS token (SMS) | blocked-access | R-05 | closed | Built behind config: `Laravel__SmsToken` / `Laravel__SmsSource` (settings table; `HostCommands` warns when empty) — R-05 PR #61 |
| BA-04 | `docs/deploy/README.md` "Waiting on the owner" | Tap secret key: needed to verify payments server-side (E1) | blocked-access | Q-04 | closed | Q-04 PR #66: config slot `Tap__SecretKey` (`TapOptions`, compose `TAP_SECRET_KEY`), runbook `docs/deploy/README.md` "Tap payment verification" (key stays with the owner); both modes tested (`TapVerificationTests.Without_a_key_every_amount_is_trusted_and_flagged`, the Q04 facts) |
| BA-05 | Rev 4 §4 item 1 | Tabby sandbox account and keys | blocked-access | F-06 | closed | F-06 PR #74: built behind configuration (`TabbyOptions`, `Tabby__SecretKey` …), proved against a fake Tabby (`CheckoutEndpointTests` F06); going live = runbook `docs/deploy/README.md` "Tabby" (same treatment as BA-04) |
| BA-06 | Rev 4 §4 item 1 | Tamara sandbox account and keys | blocked-access | F-07 | closed | F-07 PR #75: built behind configuration (`TamaraOptions`, `Tamara__ApiToken` …), proved against a fake Tamara (`CheckoutEndpointTests.Tamara.cs` F07); going live = runbook `docs/deploy/README.md` "Tamara" (as BA-04/BA-05) |
| BA-07 | `docs/STORY-LOOP.md` §7 | `AppGenesis-EG/Ewan-DotNet` org repository (second push remote) does not exist yet | blocked-access | Z-01 | open | |
| FE-1 | `frontend-handoff/FE-1-dashboard-permissions.md` | Admin portal: hide menu items and buttons by role via `admin_side_bar` / `get_my_permissions` (= F300) | fe-handoff | Z-01 | open | |
| FE-23 | `frontend-handoff/FE-23-returns.md` | Client app: show the return button once the order is delivered (= F109) | fe-handoff | Z-01 | open | |
| FE-26 | `frontend-handoff/FE-26-withdrawals.md` | Admin portal: reload the withdrawals list on a 404 from `change_status` (= F504) | fe-handoff | Z-01 | open | |
| FE-32 | `frontend-handoff/FE-32-sliders.md` | Admin portal: slider buttons check `sliders.*`; align to the backend keys `slider.*` | fe-handoff | Z-01 | open | |
| FE-33 | `frontend-handoff/FE-33-phone-digits.md` | Provider portal: Profile › Store checks 10–23 digits itself; use the per-code check of the sign-up store step (966 → 9) | fe-handoff | Z-01 | open | |
| FE-34 | `frontend-handoff/FE-34-provider-access.md` | Provider portal: "account under review" after sign-up and on a login 403 `is_active: false`; log out on a 403 with `is_ban` / `is_active: false` instead of `/402` (Q-02) | fe-handoff | Z-01 | open | |
| FE-35 | `frontend-handoff/FE-35-small-fixes.md` | Admin portal: drop the `minWalletApiBug` warning; `Deleter.vue` shows `messages` on failure (category in use); optional clean-ups (category keyword label, `pay_type_trans` workaround) (Q-03) | fe-handoff | Z-01 | open | |
| FE-36 | `frontend-handoff/FE-36-money-correctness.md` | Flutter: send Tap's `charge_id` (not `source_id`) before the owner sets the Tap key; call `charge/check` before the payment sheet; emit `FaildChargeState`; stop shipping Tap secret keys (Q-04) | fe-handoff | Z-01 | open | |
| FE-37 | `frontend-handoff/FE-37-staff-auth-fixes.md` | Vue Admin: sign out on 401, add the six settings fields, permission names are keys; Flutter/Vue Provider: codes no longer in answers in Production, tokens expire after 30 days, a client token on store routes is 401 (Q-05) | fe-handoff | Z-01 | open | |
| FE-38 | `frontend-handoff/FE-38-app-facing-fixes.md` | Flutter: page links, review images as a list, push routing by `notify_type`; Vue Provider: orders `meta.total`; Vue Admin: new statistics row, daily earnings, rating images; off-sale stores' products disappear (Q-06) | fe-handoff | Z-01 | open | |
| FE-39 | `frontend-handoff/FE-39-delivery-men.md` | Vue Admin: new Delivery men screen (list with keyword/active filters, add, edit, deactivate, delete refused with history) on `/api/dashboard/delivery_agents`; permission keys `delivery_agents.*` | fe-handoff | Z-01 | open | |
| FE-40 | `frontend-handoff/FE-40-assign-print.md` | Vue Admin: assign/unassign orders to a delivery man (batch), filter orders by delivery man, print a delivery man's sheet with a QR per order | fe-handoff | Z-01 | open | |
| FE-41 | `frontend-handoff/FE-41-receipt-confirmation.md` | Client app: confirm receipt by typing or scanning the courier's code (`can_confirm_receipt`, `delivery_agent`, `receipt_confirmed_at`); Vue Admin: mark an order with a courier delivered; timeline now marks the store's steps | fe-handoff | Z-01 | open | |
| FE-42 | `frontend-handoff/FE-42-vendor-statements.md` | Vue Admin: Vendor statements screen (list, statement, record payout), accountant pickers from the staff lookups, skip calls the role has no key for | fe-handoff | Z-01 | open | |
| FE-43 | `frontend-handoff/FE-43-cash-and-withdrawals.md` | Vue Admin: cash collections (pending by courier, record, correct, list with totals); provider dashboard and client app: own withdrawal requests and the decision notification | fe-handoff | Z-01 | open | |
| FE-44 | `frontend-handoff/FE-44-tabby.md` | Client app: Tabby as a pay type, session → Tabby page in a web view → confirm; merchant return URLs | fe-handoff | Z-01 | open | |
| FE-45 | `frontend-handoff/FE-45-tamara.md` | Client app: Tamara as a pay type (same three steps as Tabby, FE-44) | fe-handoff | Z-01 | open | |
| FE-46 | `frontend-handoff/FE-46-targeted-coupons.md` | Dashboard coupon form: audience picker, user search, segment checkboxes; client app: `coupon` notification | fe-handoff | Z-01 | open | |
| S055-Q1 | `specs/055-full-qc/spec.md` | Flutter sign-up OTP never completed: `client/verify` without `phone_code` answered 404 | bug | S-055 | closed | PR #60: `phone_code` from `country_id` (`ClientAuthFeatures`); `deltas/S-026.json`; `AppJourneyTests.A_new_client_buys_the_store_delivers_and_the_client_rates_it` |
| S055-Q2 | `specs/055-full-qc/spec.md` | Product details 404 on `release` builds (v2 alias missing) (= F100) | gap | S-055 | closed | PR #60: `GET /api/v2/client/products/{id}` in `ClientCatalogEndpoints.cs`; route gate demands delivered approved additions |
| S055-Q3 | `specs/055-full-qc/spec.md` | A push failure turned a committed request into a 500 | bug | S-055 | closed | PR #60: `FcmPushNotifier` logs and counts the push as not sent; `AppJourneyTests.A_client_cancels_and_withdraws_and_the_accountant_decides_within_the_accountant_role` |
| R05-IMG | `specs/R05-deployment/spec.md` | Uploaded images and `dashboardAssets` placeholders were not served (Laravel's nginx served them) | gap | R-05 | closed | PR #61: `StaticAssets.cs` serves `/storage/*` and `wwwroot`; `DeploymentCommandTests.Uploaded_files_and_dashboard_assets_are_served_like_nginx_did` |
| S055-D2 | `specs/055-full-qc/spec.md` decision 4; verification record | Browser E2E of the Vue portals (`qc-playwright-runner`) deferred until a deployed environment exists | deferred | Z-01 | open | |
| S025-I7 | `specs/025-rate-titles-reject-reasons/deep-review.md` Issue 7 | S-016…S-024 update handlers look the row up before validating (404 where Laravel answers 422) | bug | Q-05 | closed | Q-05 PR #67, decision 12: City, District, Color, Size and Feature updates validate before the row lookup (422 before 404, as Laravel's FormRequest); Country and Category keep the lookup first (Laravel's own order there) |
| DEC-S047-6 | `specs/047-returns/verification-record.md` | Provider's return `reject_reason` is not stored (always `""`, as Laravel); FE-23 says owner decision pending | design | Q-06 | closed | Q-06 PR #68, decision 8: nullable `return_items.reject_reason` (migration ReturnRejectReason) stores and prints the reason |
| DEC-S053-2 | `specs/053-home-statistics/verification-record.md` | "Daily earnings" compare with the current second, so they are practically always empty | design | Q-06 | closed | Q-06 PR #68, decision 9: daily earnings = today in Riyadh |
| DEC-S021 | `specs/021-sliders/verification-record.md` | Deviations D2 (V2 without `product_ids` saves), D6 (only MySQL-refused writes become the masked 422) | design | S-021 | closed | Decided (owner delegation 2026-12-09); S-021 PR #59; FE-32 |
| DEC-S026 | `specs/026-client-auth/spec.md` Clarifications | Decisions 1–2: login keeps the account's locale; a device token moves to the account that logged in (R-08 → E5) | design | S-026 | closed | Decided (owner delegation 2026-12-09); S-026 PR #30 |
| Q02-N1 | `specs/Q02-provider-scoping/spec.md` (ground check) | Provider routes accept any account's token (only `auth:api`; design §4 class 1 user-type guard never built); Q-02 closed only login and step 2 | gap | Q-05 | closed | Q-05 PR #67, decision 11: `LaravelAuthFilter` refuses a non-store account on every authenticated `api/provider/*` and `api/v2/provider/*` route with 401 `provider_account_required` (ProviderMiddleware's answer); logout exempt |
| Q02-N2 | `specs/Q02-provider-scoping/spec.md` decision 6 | Products of a store an admin deactivated or banned stay in client product lists, carts and checkout (Q-02 hides only the store lists) | gap | Q-06 | closed | Q-06 PR #68, decision 10: one `OnSale` filter on every client product read, cart and checkout |
| Q04-N1 | `specs/Q04-money-correctness/spec.md` decision 10 | The Flutter `release` app embeds Tap secret keys (live and sandbox) in `go_sell_service.dart`: the owner rotates them, the app stops shipping them (FE-36 item 3) | bug | Z-01 | open | |
| Q04-N2 | `specs/Q04-money-correctness/spec.md` decision 7 | An accepted return refunds the line's paid price only; the VAT charged on that line (and any shipping) is never given back | design | Q-06 | closed | Q-06 PR #68, decision 11: an accepted return also credits the line's VAT (shipping is not given back) |
| DEC-Q02 | `specs/Q02-provider-scoping/spec.md` Clarifications | Decisions 1–8: non-provider login refusal shape, `products/{id}` = product id, standing check on `auth:api` (optional-auth routes unchecked), own notifications, new stores inactive until approved via `is_active` | design | Q-02 | closed | Decided (owner delegation 2026-12-09); Q-02 PR #64 |
| DEC-Q03 | `specs/Q03-small-fixes/spec.md` Clarifications | Decisions 1–9: query kept on every page link, `min_provider_wallet` ±1,000,000, category in-use 422 (`messages`), `fcm_update` approved addition, each language in its own words (English attribute names dropped; F213/F513 included), level-scoped category search, substring feature search | design | Q-03 | closed | Decided (owner delegation 2026-12-09); Q-03 PR #65 |
| DEC-Q04 | `specs/Q04-money-correctness/spec.md` Clarifications | Decisions 1–10: Tap verification behind `Tap:SecretKey` (off = trusted + flagged), key only after the app sends `charge_id`, captured-but-refused money kept unallocated, checkout-or-own-total scope, `charge/check` + kept out-of-limit money, one free-shipping rule, return credit = paid share, deltas, route-story rows, exposed app keys | design | Q-04 | closed | Decided (owner delegation 2026-12-09); Q-04 PR #66 |
| DEC-Q05 | `specs/Q05-staff-auth-fixes/spec.md` Clarifications | Decisions 1–13: split into Q-05/Q-06, logout for any token and 401 for non-staff, legacy permission names resolved to keys, delete unused roles, any valid profile e-mail, superadmin holds every permission, six settings keys, `provider_add_product` on own products, random hidden codes, 30-day tokens with a legacy cutoff, store routes need a store account, validate before lookup, deltas | design | Q-05 | closed | Decided (owner delegation 2026-12-09); Q-05 PR #67 |
| DEC-Q06 | `specs/Q06-app-facing-fixes/spec.md` Clarifications | Decisions 1–12: order list pages and the `linkss` copy, review images as a list, push data keys, store id and name, store order totals, the left-the-store row, store name in pushes, stored return reject reason (text column), daily = today in Riyadh, the `OnSale` filter, VAT on return credits, deltas | design | Q-06 | closed | Decided (owner delegation 2026-12-09); Q-06 PR #68 |
| DEC-S027 | `specs/027-client-account/spec.md` Clarifications | Decisions 1–2: account delete is a soft delete with devices removed; orders' address FK SET NULL | design | S-027 | closed | Decided (owner delegation 2026-12-09); S-027 PR #31 |
| DEC-S028 | `specs/028-provider-auth/spec.md` Clarifications | Decisions 1–4: registration step derived; one store per account; seeded step 2; category sync rules | design | S-028 | closed | Decided (owner delegation 2026-12-09); S-028 PR #32 |
| DEC-S029 | `specs/029-provider-account/spec.md` Clarifications | Decisions 1–2: null in NOT NULL columns stored as `''`/`false`; type-agnostic routes reuse the client handlers | design | S-029 | closed | Decided (owner delegation 2026-12-09); S-029 PR #33 |
| DEC-S030 | `specs/030-staff-auth-managers/verification-record.md` | Decisions 1–6: `user_type`, superadmin `role: null`, grouped keyword filter, superadmin not assignable, phone collision 422, soft delete | design | S-030 | closed | Decided (owner delegation 2026-12-09); S-030 PR #34 |
| DEC-S031 | `specs/031-roles-permissions/verification-record.md` | Decisions 1–4: superadmin role hidden, repeated ids link once, unique `back_route_name`, permission delete removes role links | design | S-031 | closed | Decided (owner delegation 2026-12-09); S-031 PR #35 |
| DEC-S032 | `specs/032-permission-labels-categories/verification-record.md` | Decisions 1–2: in-use label/category deletes refused (FE-9); new ones go last | design | S-032 | closed | Decided (owner delegation 2026-12-09); S-032 PR #36; FE-9 |
| DEC-S033 | `specs/033-dashboard-clients-providers/verification-record.md` | Decisions 1–4: route ownership moves; client update keeps location; avatar stored; soft deletes | design | S-033 | closed | Decided (owner delegation 2026-12-09); S-033 PR #37 |
| DEC-S034 | `specs/034-provider-products/verification-record.md` | Decisions 1–5: priced variant needs `product_detail_id`; colour/size filter works; history blocks delete; own images only; route moves | design | S-034 | closed | Decided (owner delegation 2026-12-09); S-034 PR #38; FE-10 |
| DEC-S035 | `specs/035-provider-own-products/verification-record.md` | Decisions 1–7: own-products scoping, `offer_price` update, soft delete, V1 follows V2 verification, `code`, popularity sorts | design | S-035 | closed | Decided (owner delegation 2026-12-09); S-035 PR #39; FE-11 |
| DEC-S036 | `specs/036-dashboard-products/verification-record.md` | Decisions 1–10: grouped keyword, sort whitelist, leaf categories, 500s turned into answers, provider store/update fixes | design | S-036 | closed | Decided (owner delegation 2026-12-09); S-036 PR #40; FE-12 |
| DEC-S037 | `specs/037-dashboard-products-v2/verification-record.md` | Decisions 1–9: V2 keyword/sort, revision merge fixes, V2 routes need product permissions | design | S-037 | closed | Decided (owner delegation 2026-12-09); S-037 PR #41; FE-13 |
| DEC-S038 | `specs/038-product-verification/verification-record.md` | Decisions 1–7: verification needs product permissions, one-time codes redacted, `changes` fixes, push locale, Riyadh "today" | design | S-038 | closed | Decided (owner delegation 2026-12-09); S-038 PR #42; FE-14 |
| DEC-S039 | `specs/039-client-catalogue/verification-record.md` | Decisions 1–9: empty features, category filter, search shows only active verified products, search-history privacy | design | S-039 | closed | Decided (owner delegation 2026-12-09); S-039 PR #43; FE-15 |
| DEC-S040 | `specs/040-favourites/spec.md` Clarifications | Decisions 1–6 (favourites) | design | S-040 | closed | Decided (owner delegation 2026-12-09); S-040 PR #44; FE-16 |
| DEC-S041 | `specs/041-carts/spec.md` Clarifications | Decisions 1–8: empty cart 200 instead of 500; own-cart deletes; Laravel's totals and preview kept | design | S-041 | closed | Decided (owner delegation 2026-12-09); S-041 PR #45; FE-17 |
| DEC-S042 | `specs/042-coupons/spec.md` Clarifications | Decisions 1–10 (coupons) | design | S-042 | closed | Decided (owner delegation 2026-12-09); S-042 PR #46; FE-18 |
| DEC-S043 | `specs/043-checkout/spec.md` Clarifications | Decisions 1–11 (checkout; E2 decided; E1 → Q-04, E-43a → F125) | design | S-043 | closed | Decided (owner delegation 2026-12-09); S-043 PR #47; FE-19 |
| DEC-S044 | `specs/044-client-orders/spec.md` Clarifications | Decisions 1–9: refund only what was captured (E9) | design | S-044 | closed | Decided (owner delegation 2026-12-09); S-044 PR #48; FE-20 |
| DEC-S045 | `specs/045-provider-orders/spec.md` Clarifications | Decisions 1–10: own orders in allowed statuses, vendor ledger on delivery, captured refunds (E-45a → Q-05, E-45b → E8) | design | S-045 | closed | Decided (owner delegation 2026-12-09); S-045 PR #49; FE-21 |
| DEC-S046 | `specs/046-dashboard-orders/spec.md` Clarifications | Decisions 1–5: orders with money or records are not deleted; dashboard orders need staff | design | S-046 | closed | Decided (owner delegation 2026-12-09); S-046 PR #50; FE-22 |
| DEC-S047 | `specs/047-returns/spec.md` Clarifications | Decisions 3–4: returns only after delivery; refunds from captured money with vendor ledger reversal (E3 → Q-04, decision 6 → DEC-S047-6) | design | S-047 | closed | Decided (owner delegation 2026-12-09); S-047 PR #51; FE-23 |
| DEC-S048 | `specs/048-ratings/spec.md` Clarifications | Decisions 1, 2, 4: own lines only, one rating per line (replace), half stars and recomputed average | design | S-048 | closed | Decided (owner delegation 2026-12-09); S-048 PR #52; FE-24 |
| DEC-S049 | `specs/049-wallets/spec.md` Clarifications | Decisions 1, 4: a gateway id credits once and is flagged; staff debits cannot overdraw (E1 → Q-04) | design | S-049 | closed | Decided (owner delegation 2026-12-09); S-049 PR #53; FE-25 |
| DEC-S050 | `specs/050-withdrawals/spec.md` Clarifications | Decisions 2, 3, 5: unimplemented routes keep 500; decided once with a conditional debit; reject reason stored | design | S-050 | closed | Decided (owner delegation 2026-12-09); S-050 PR #54; FE-26 |
| DEC-S051 | `specs/051-notifications/spec.md` Clarifications | Decisions 1–2 reproduced from Laravel (list marks all read; title without the request locale fails as PHP) | design | S-051 | closed | Decided (owner delegation 2026-12-09); S-051 PR #55; FE-27 |
| DEC-S052 | `specs/052-dashboard-notifications/spec.md` Clarifications | Decision 3: `read_notification` limited to staff notifications | design | S-052 | closed | Decided (owner delegation 2026-12-09); S-052 PR #56; FE-28 |
| DEC-S054 | `specs/054-web-routes/spec.md` Clarifications | Decision 2: the 11 dead Blade-admin web routes and `broadcasting/auth` answer 404 | design | S-054 | closed | Decided (owner delegation 2026-12-09); S-054 PR #58; FE-30 |
| DEC-S055 | `specs/055-full-qc/verification-record.md` | Decision 1: Q1–Q3 fixed under rev 4 "fix bugs" (decision 2 → S055-D2) | design | S-055 | closed | Decided (owner delegation 2026-12-09); S-055 PR #60; FE-31 |
| DEC-R03 | `specs/R03-roles-permissions/spec.md` | FR-002 decision: allowed iff staff, active, not banned, and superadmin or the role grants the key (with Laravel's implications) | design | R-03 | closed | Decided (owner delegation 2026-12-09); R-03 PR #19; FE-1 |
| DEC-R05 | `specs/R05-deployment/verification-record.md` | D1–D7: migrate on start, settings refused, readiness without a route, public storage, placeholders, `Staging` on the dev server, Railway untouched | design | R-05 | closed | Decided (owner delegation 2026-12-09); R-05 PR #61; `docs/deploy/README.md` |
| DEC-F01 | `specs/F01-delivery-men/spec.md` Clarifications | Decisions 1–6: dashboard resource routes + active picker, fields and country digit rule, filters, no delete with history, `delivery_agents.*` keys (accountant reads), deactivation kept for F-02 | design | F-01 | closed | F-01 PR #69: `DeliveryAgentEndpointTests` (Category F01), FE-39 |
| DEC-F02 | `specs/F02-assign-print/spec.md` Clarifications | Decisions 1–7: batch assign to an active delivery man (validated all or nothing), assignable statuses preparing/exit_from_the_store/in_the_way, unassign, key `orders.assign_delivery`, orders filter + resource keys, print-sheet data with cash to collect, receipt code as QR value | design | F-02 | closed | F-02 PR #70: `DeliveryAssignmentTests` (Category F02), `deltas/F-02.json`, FE-40 |
| DEC-F03 | `specs/F03-receipt-confirmation/spec.md` Clarifications | Decisions 1–6: client confirm route (code typed or scanned, trimmed, case-insensitive), only while the courier holds the order, repeat answers 200 unchanged, one transaction with history + vendor earnings + store push, staff override `mark_delivered` (`orders.assign_delivery`), resource keys without the code, timeline of every actor | design | F-03 | closed | F-03 PR #71: `ReceiptConfirmationTests` |
| DEC-F04 | `specs/F04-vendor-statement/spec.md` Clarifications | Decisions 1–6: vendor list with period figures and all-time balance, statement with ledger entries, payout never above the balance (row lock), `accounting.*` keys for the accountant, staff lookups, no vendor-side view in rev 4 | design | F-04 | closed | F-04 PR #72: `VendorStatementTests` |
| DEC-F05 | `specs/F05-cash-wallet/spec.md` Clarifications | Decisions 1–8: pending cash (delivered/finished cash orders without a live collection), record once per order (order lock, note for a difference), corrections as new rows, live-row list with totals, `cash_collections.*` keys for the accountant, own withdrawals list, decision notice, provider request notifies staff | design | F-05 | closed | F-05 PR #73: `CashCollectionTests` |
| DEC-F06 | `specs/F06-tabby/spec.md` Clarifications | Decisions 1–8: Tabby off without keys (no trust-and-flag), session per payment with the Q-04 scope rule, capture only after Tabby confirms an authorization of the exact amount (app and webhook share it, row lock, once), webhook secret header, refunds of Tabby money back to Tabby via a worker (4xx → failed + staff notice, 5xx → retried) | design | F-06 | closed | F-06 PR #74: `CheckoutEndpointTests` (F06) |
| DEC-F07 | `specs/F07-tamara/spec.md` Clarifications | Decisions 1–7: Tamara off without keys; F-06's flow generalised to an instalment contract (Tabby and Tamara two implementations); Tamara session; authorise-then-capture; HS256 notification token; cancel/simplified refund; FE-45 | design | F-07 | closed | F-07 PR #75: `CheckoutEndpointTests.Tamara.cs` (F07) + F-06 tests unchanged |
| DEC-F08 | `specs/F08-targeted-coupons/spec.md` Clarifications | Decisions 1–7: one audience per coupon (everyone / users / segments); live segments new_customers, clients, providers; eligibility inside the one coupon check (cart + checkout); dashboard input; notices once per user / per added segment; additive dashboard output; FE-46 | design | F-08 | closed | F-08 PR #TBD: `TargetedCouponTests` (F08) |
