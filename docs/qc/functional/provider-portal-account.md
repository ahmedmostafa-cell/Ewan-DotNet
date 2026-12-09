# Functional Tests — Provider Portal: Account, Home, Notifications & Wallet

## Story objective

The **Vue Provider portal** (`Ewan-Vue-Provider`, branch `feature/ui-unified-shell`) is the web panel a store owner
(provider) uses. This file covers everything around the provider's *account*: signing in, the three-step sign-up with a
phone code (OTP), forgotten password, signing out and being signed out (expired / deleted account), the app shell
(sidebar, top bar, quick dock, global search, error pages), the home dashboard (store card, wallet card, alerts,
onboarding checklist, store-performance charts), the profile (account, store data, password), notifications (bell, list,
details, delete, delete all), the wallet (movements, withdrawal request) and Arabic/English with RTL.

Screens and routes: `/auth/login`, `/auth/register`, `/auth/verify`, `/auth/edit-phone`, `/auth/details`,
`/auth/forget-password`, `/auth/check-code`, `/auth/reset-password`, `/` (home), `/profile`, `/profile/provider`,
`/profile/reset-password`, `/notifications`, `/notifications/show/:id`, `/wallet/transactions`, `/wallet/withdrawals-form`,
`/402` (shows "Access denied"), `/403` (shows "Too many requests" with a 60 s countdown), `/500`, any unknown URL (404 page).
Catalogue and orders screens are in `provider-portal-catalogue-orders.md` (prefix PP2).

Stories covered: S-028 provider auth, S-029 provider account, S-049 wallets (+ S-050 withdrawals on the admin side),
S-051 notifications, S-053 home statistics, S-016/S-017/S-018 country/city/district pickers, S-022 categories (sign-up picker).
FE handoffs: FE-2 (deleted account → 401), FE-5 (district picker), FE-25/FE-26 (wallet/withdrawals), FE-27 (notifications), FE-29 (provider home).

> **Tags** — `[built]` screen/control exists, run it now · `[partial]` works but not as intended (actual behaviour + finding id) · `[gap]` not built / no UI; intended behaviour written, finding id given.
> **Accounts** — providers `provider1@ewan.test` … `provider6@ewan.test`, phone code **+966**, phones `510001000` … `510001005`; clients `client1…client30` (`510100000…510100029`, client30 is banned); staff `superadmin@ewan.test` / `admin@ewan.test` / `accountant@ewan.test` (966 `510000001…3`). Every seeded account uses **the demo password (see README)**. With SMS switched off (local/dev) every phone code is **1111**.
> **Seeded wallets** — provider1: deposit 500, accepted withdrawal 200 (balance 300); provider2: deposit 750, one **pending** withdrawal 300 (balance 750); provider3: deposit 1000, rejected withdrawal (balance 1000). Amounts in SAR.
> The portal has **no staff-style roles**: every signed-in provider sees every menu item. "Role" cases below are about *which kind of account* reaches the portal and about another store's data.

## A. Sign in & session

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| PP1-001 | [built] Login page layout | Open `/auth/login` signed out. | Split-screen auth shell: brand side + form with country-code picker, phone field, password field (eye toggle), "Forgot password?" link, Sign in button, "Don't have an account? Register" link, language switch button. | ☐ |
| PP1-002 | [built] Successful sign-in (provider1) | On `/auth/login` pick code **+966**, phone `510001000`, the demo password → Sign in. | Button shows a spinner + "Signing in…", then success toast; lands on home `/`; top bar shows provider1's name/e-mail in the profile menu. | ☐ |
| PP1-003 | [built] Phone required | Leave phone empty, fill password → Sign in. | Inline "phone number is required" error under the phone; no request sent; stays on page. | ☐ |
| PP1-004 | [built] Password required | Fill +966 `510001000`, leave password empty → Sign in. | Inline "password is required" error; nothing sent. | ☐ |
| PP1-005 | [built] Wrong password | +966 `510001000` with password `Wrong#Pass1` → Sign in. | Error toast with the API's "invalid credentials/failed" text; still on `/auth/login`, no token stored. (The API answers HTTP 402; the global handler tries to open the "Too many requests" page but the guard bounces a signed-out user back — at most a brief flicker, see F204.) | ☐ |
| PP1-006 | [built] Unknown phone | +966 `599999999` + any password → Sign in. | Error toast "invalid credentials" (validation message from the API); stays on login. | ☐ |
| PP1-007 | [built] Phone field accepts digits only | Try to type `abc` or an e-mail `provider1@ewan.test` into the phone field. | The field is numeric: letters are not accepted. E-mail sign-in is not offered by this screen (API supports it — F209). | ☐ |
| PP1-008 | [built] Phone with a leading 0 | +966 `0510001000` + demo password → Sign in. | Signs in (the API drops one leading 0). | ☐ |
| PP1-009 | [partial] Banned provider cannot sign in | In Admin portal ban provider6 (Providers > provider6 > ban, reason "QC ban"). In the provider portal sign in as +966 `510001005` + demo password. | Error toast containing the ban message with the reason "QC ban"; stays on login. Restore provider6 afterwards. | ☐ |
| PP1-010 | [built] Inactive provider cannot sign in | In Admin portal set provider5 inactive (verified phone). Sign in as +966 `510001004`. | Error toast "account is not activated"; stays on login. Re-activate afterwards. | ☐ |
| PP1-011 | [built] Unverified account is sent to the code step | Register a new account (PP1-020) but close the tab on the code step. Later sign in with that phone + its password. | Error toast "account is not activated"; the app opens `/auth/verify` for that phone; entering code 1111 continues the sign-up (PP1-030). | ☐ |
| PP1-012 | [built] Store step not finished → store form | Complete steps 1–2 of sign-up for a new phone (PP1-020, PP1-030) but do not submit the store step. Sign in with that phone. | Toast "complete your registration"; the browser opens `/auth/details` (store form) with the step indicator at step 3; submitting it finishes sign-up. | ☐ |
| PP1-013 | [partial] Client account trying the provider portal | Sign in as client1: +966 `510100000` + demo password. | **Expected (business):** refused with a clear "not a provider account" message. **Actual (per code):** the API answers "complete your registration" with a usable token and the portal opens `/auth/details`; filling the store form attaches a store to the client account, after which it can sign in as a provider (F201). Record what happens; do NOT finish the store form on shared data. | ☐ |
| PP1-014 | [partial] Banned client trying the provider portal | Sign in as client30 (+966 `510100029`). | Same path as PP1-013 (store form), not the ban message — the store-step check runs before the ban check (F201). | ☐ |
| PP1-015 | [partial] Staff account trying the provider portal | Sign in as admin: +966 `510000002` + demo password. | Refused, stays on login. Actual toast is the generic "Sign-in failed" text, not the API's "you are trying to sign in with an admin account" message (F202). No token stored (reload `/` → back to login). | ☐ |
| PP1-016 | [built] Double-click Sign in | Fill valid provider1 credentials, double-click Sign in quickly. | Button disabled while signing in; one sign-in, one success toast. | ☐ |
| PP1-017 | [built] Signed-in user cannot reopen auth pages | Signed in as provider1, type `/auth/login` (then `/auth/register`) in the address bar. | Redirected to home `/`. | ☐ |
| PP1-018 | [built] Protected page while signed out | Signed out, open `/orders` directly. | Redirected to `/auth/login`. | ☐ |
| PP1-019 | [built] Return to the last page after a 401 | Signed in as provider1 in browser A on `/wallet/transactions`. Revoke that token: copy it from DevTools > Application > Local Storage `token_ewan_provider`, paste it into the same key in browser B, open the portal in B and click Logout. Back in browser A click the "Withdraw" button. | Browser A lands on `/auth/login`; after signing in again it returns to the page that was open when the session failed (the withdrawal form) instead of home. | ☐ |

## B. Registration (3 steps) & phone code

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| PP1-020 | [built] Step 1 happy path | `/auth/register`: name `QC Store Owner`, e-mail `qc.prov+<timestamp>@test.com`, code +966, phone `5<8 unused digits>` (e.g. `512345678`), password `Qc#Pass2026`, confirm same → Continue. | Step indicator 1 of 3 → success toast "code sent"; opens `/auth/verify` showing "code sent to •••• 5678". | ☐ |
| PP1-021 | [built] Required fields | Submit step 1 empty. | Inline "is required" errors on name, e-mail, phone, password, confirm; nothing sent. | ☐ |
| PP1-022 | [built] Name length boundaries | Name `Ab` (2 chars) → Continue; then a 251-char name; then exactly 3 chars `Abc`. | 2 and 251 chars: inline "3–250 characters" error. 3 chars: accepted. | ☐ |
| PP1-023 | [built] Invalid e-mail | E-mail `qc.prov@` → Continue. | Inline "invalid e-mail" error. | ☐ |
| PP1-024 | [built] E-mail already used | E-mail `provider1@ewan.test`, other fields valid and unused → Continue. | Error toast "e-mail already taken" from the API; stays on step 1. | ☐ |
| PP1-025 | [built] Saudi phone length (exactly 9 digits) | +966 with `51234567` (8 digits), then `5123456789` (10 digits), then `512345678` (9). | 8 and 10: inline "must be exactly 9 digits". 9: accepted. | ☐ |
| PP1-026 | [built] Phone already used | +966 `510001000` (provider1's) with a new e-mail → Continue. | Error toast "phone already taken"; stays on step 1. | ☐ |
| PP1-027 | [built] Weak password rule | Password `qcpass2026` (no upper case/symbol), then `Qc#pas1` (7 chars), then `Qc#Pass2026`. | First two: inline "8+ characters with upper, lower, digit and symbol". Third accepted. | ☐ |
| PP1-028 | [built] Confirmation mismatch | Password `Qc#Pass2026`, confirm `Qc#Pass2027`. | Inline "passwords do not match"; nothing sent. | ☐ |
| PP1-029 | [built] Code step without a phone | Open `/auth/verify` directly in a fresh tab (no sign-up in progress). | Redirected to `/auth/register`. | ☐ |
| PP1-030 | [built] Correct code | On `/auth/verify` after PP1-020, type `1111`. | Submits automatically when 4 digits are typed; toast "verified"; opens `/auth/details` (step 3). | ☐ |
| PP1-031 | [built] Wrong code | Type `2222`. | Boxes turn red, error under them (API message, e.g. invalid code); boxes cleared; stays on step 2. | ☐ |
| PP1-032 | [built] Incomplete code | Type `11` and click Confirm. | Inline "enter the 4-digit code"; nothing sent. | ☐ |
| PP1-033 | [built] Code field accepts digits only / paste | Type `a1b2`, then paste `1111`. | Letters ignored; paste fills all four boxes and submits. | ☐ |
| PP1-034 | [built] Resend timer and resend | On the code step wait for the 60 s countdown, click Resend. | Countdown "Resend in N s" first; after 0, "Resend" link appears; click → toast "code resent", timer restarts at 60; code 1111 still works. | ☐ |
| PP1-035 | [built] Change the number during sign-up | On the code step click "Change number" → `/auth/edit-phone`: +966 `512345679` (unused) → Send. | Toast "code sent"; back on `/auth/verify` showing "•••• 5679"; code 1111 verifies the new number. | ☐ |
| PP1-036 | [built] Change number — invalid length / used number | On `/auth/edit-phone` enter `5123` → Send; then `510001001` (provider2). | Short number: inline "exactly 9 digits". Used number: error toast from the API; stays. | ☐ |
| PP1-037 | [built] Store step layout & dependent pickers (S-016/17/18, FE-5) | On `/auth/details`: store name, store e-mail, Country, store phone (prefix follows the country), City (disabled placeholder "pick a country first"), District ("pick a city first"), address (optional), categories tree. Pick Saudi Arabia → City list loads; pick Riyadh → District list loads. | City/District stay disabled until their parent is chosen; lists show only children of the chosen parent; store-phone prefix shows `+966`. | ☐ |
| PP1-038 | [built] Changing country/city clears the children | Pick country → city → district, then change the country; then (after re-picking) change the city. | Changing country empties City and District; changing city empties District. | ☐ |
| PP1-039 | [built] Store step happy path | Store name `QC Store`, e-mail `qc.store+<ts>@test.com`, Saudi Arabia, store phone `512340000` (unused), Riyadh, a district, address `King Fahd Rd`, tick 2 sub-categories under one main category → Finish. | Success toast "registration completed"; redirected to `/auth/login`; signing in with the step-1 phone/password works and the home shows "Welcome, QC Store". | ☐ |
| PP1-040 | [built] Store step required checks | Submit the store form empty. | Inline errors on store name, e-mail, country, store phone, city, district and "pick at least one category". | ☐ |
| PP1-041 | [built] Store phone length by country | Saudi Arabia + store phone `51234` → Finish; Egypt (code 20) + `512345678` (9 digits). | Saudi: "exactly 9 digits". Egypt: "exactly 10 digits". | ☐ |
| PP1-042 | [built] Address length | Address `A` (1 char) → Finish; then 226 chars. | Inline "2–225 characters"; empty address is allowed. | ☐ |
| PP1-043 | [built] Only sub-categories count | Tick only a main (parent) category with no children ticked → Finish. | "Pick at least one category" error (parents are groups only). | ☐ |
| PP1-044 | [built] Store e-mail / phone already used by a store | Store e-mail = provider1's store e-mail (see Admin > Providers > provider1), or store phone `510001000` → Finish. | Error toast "already taken" from the API; stays on step 3. | ☐ |
| PP1-045 | [built] Store step without the sign-up token | In a fresh browser profile open `/auth/details`. | Yellow note "your sign-up session is missing — sign in to continue" with a Sign in link; no form. | ☐ |
| PP1-046 | [built] City with no districts (FE-5) | Pick a city that has no districts (create one in Admin > Cities if needed). | District list is empty; Finish blocked with "district is required". | ☐ |

## C. Forgot / reset password

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| PP1-050 | [built] Forgot-password link | On `/auth/login` click "Forgot password?". | Opens `/auth/forget-password` with code picker + phone and "Send code". | ☐ |
| PP1-051 | [built] Send code — happy path | +966 `510001002` (provider3) → Send code. | Toast "code sent"; opens `/auth/check-code` showing "•••• 1002". | ☐ |
| PP1-052 | [built] Send code — phone length | +966 `5100010` → Send code. | Inline "exactly 9 digits"; nothing sent. | ☐ |
| PP1-053 | [built] Send code — not a provider | +966 `510100000` (client1) → Send code. | Error toast (API "not found"); stays on the page. | ☐ |
| PP1-054 | [partial] Check code — Saudi number refused (F200) | After PP1-051 type code `1111`. | **Expected:** code accepted, opens `/auth/reset-password`. **Actual (per code):** the API's check-code step requires a 10–23-digit phone, so every 9-digit Saudi number gets a red validation error under the boxes and the reset cannot be completed (F200, kept from Laravel). | ☐ |
| PP1-055 | [built] Check code — wrong code | On `/auth/check-code` type `9999`. | Red error under the boxes; stays. | ☐ |
| PP1-056 | [built] "Change number" on the reset code step | Click "Change number". | Goes back to `/auth/forget-password` (not the sign-up edit-phone page). | ☐ |
| PP1-057 | [built] Reset page without previous steps | Fresh tab: open `/auth/reset-password`. | Redirected to `/auth/forget-password`. | ☐ |
| PP1-058 | [built] New password rules | (Requires a provider whose phone passes PP1-054, e.g. an Egyptian 10-digit provider created in Admin.) On `/auth/reset-password`: `abc` → Save; `Qc#Pass2026` + confirm `Qc#Pass2027`; then both `Qc#Pass2026`. | Weak: inline rule error. Mismatch: "passwords do not match". Valid: toast "password changed"; redirected to `/auth/login`; old password fails, new one works. | ☐ |
| PP1-059 | [built] Reset refuses the current password | Same as PP1-058 but set the new password equal to the current one. | Error toast "please try a new password"; stays. | ☐ |

## D. Sign out, expired session, deleted / banned account

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| PP1-060 | [built] Logout from the profile menu | Signed in as provider1, open the avatar menu (top bar) → Logout. | Success toast "signed out"; lands on `/auth/login`; Back button / reopening `/` returns to login. | ☐ |
| PP1-061 | [built] Logout from the Profile page | `/profile` → red "Logout" button at the end of the tab bar. | Same as PP1-060; button disabled while signing out. | ☐ |
| PP1-062 | [built] Old token is dead after logout | Signed in as provider1, copy the `token_ewan_provider` value from DevTools > Local Storage; Logout; paste the copied value back into Local Storage and open `/orders`. | The first API call is refused (401); the portal clears the token and shows the login page; no orders are shown. | ☐ |
| PP1-063 | [built] Deleted account is signed out (FE-2) | Sign in as provider4 (+966 `510001003`). In Admin portal (superadmin) delete provider4 (Providers > delete). Back in the provider portal click any menu item (e.g. Orders). | The request is refused (401) and the portal goes straight to `/auth/login`; signing in again fails with "invalid credentials". (Use a disposable provider if provider4 is needed later.) | ☐ |
| PP1-064 | [partial] Provider banned while signed in | Sign in as provider6; in Admin ban provider6; in the portal keep navigating (Orders, Wallet). | **Expected (business):** the session ends. **Actual:** the existing session keeps working until logout; only the next sign-in shows the ban message (F203, no per-request ban check — kept from Laravel). Unban afterwards. | ☐ |
| PP1-065 | [built] Logout when the token is already invalid | Make the token invalid (PP1-062 approach), then click Logout. | No error toast; goes to `/auth/login` (a 401 on logout still signs out locally). | ☐ |

## E. App shell: sidebar, top bar, quick dock, search, error pages

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| PP1-070 | [built] Sidebar items | Signed in as provider1, look at the sidebar. | Items in order: Home · Wallet (Transactions, Withdrawals) · Products (Accepted, Pending review, Rejected) + a "+" add-product shortcut · Categories · Orders · Notifications. No "Charge wallet" entry (hidden on purpose). | ☐ |
| PP1-071 | [built] Active item highlighting | Open `/products/pending`, then `/products/show/<id>` from search, then `/orders/show/<id>`. | Only the matching item/child is highlighted ("Pending review" for the first; Products/Orders parent for details pages). | ☐ |
| PP1-072 | [built] Collapse to rail & persistence | Click "Collapse" at the sidebar bottom; reload. | Sidebar shrinks to icons with tooltips; state survives reload. Expand restores. | ☐ |
| PP1-073 | [built] Mobile drawer | Resize to < 992 px; tap the hamburger; tap a menu item. | Drawer opens over a scrim; selecting an item navigates and closes it. | ☐ |
| PP1-074 | [built] Profile menu | Click the avatar in the top bar. | Menu shows full name + e-mail, "View profile" (→ `/profile`) and red "Logout". | ☐ |
| PP1-075 | [built] Quick dock | On any page look at the floating dock (desktop: side edge). | Groups: Orders (New orders → `/orders?status=pending`, Orders), Products (Add product, Pending products), Wallet (Withdraw, Transactions), Store (Edit store → `/profile/provider`). Each link opens its page; the current one is highlighted; collapse state is remembered after reload. | ☐ |
| PP1-076 | [built] Global search — pages | Press `/` (not in a text field) → the search opens; type `wallet`, then Arabic `محفظة`. | Page results "Wallet transactions" / "Withdraw" in both languages; Enter opens the first. | ☐ |
| PP1-077 | [built] Global search — order number | Type the id of one of provider1's orders (from Orders list). | That order is the first result with status and total; click → `/orders/show/<id>`. Another store's order number → no order result. | ☐ |
| PP1-078 | [built] Global search — client name & product name | Type part of a client name seen in provider1's orders; then part of one of provider1's product names. | Customer result ("N orders" → orders list filtered by that client) and product result (code + status). Arabic letter variants (أ/ا, ة/ه) still match. | ☐ |
| PP1-079 | [partial] Global search — open a product | Click a product result. | Opens `/products/show/<product id>` — the details page looks the id up as a *store listing*, so it can show a different product or the error state (F214, see PP2). | ☐ |
| PP1-080 | [built] 404 page | Open `/does-not-exist`. | "Page not found" page with the requested path, "Home" button (and "Back" when there is history). | ☐ |
| PP1-081 | [built] 500 page on a failed page load | With DevTools set Network to Offline, click a menu item not yet visited (e.g. Categories on a fresh load). | "Something went wrong" (500) page with a Retry button; going back online and Retry opens the page. | ☐ |
| PP1-082 | [built] Rate-limit page (429) | Rapidly refresh `/orders` until the API returns 429 (60 requests/min per user). | "Too many requests" page with a 60 s countdown; Retry enabled at 0 returns to the previous page. Dashboard charts retry silently instead (no redirect). | ☐ |
| PP1-083 | [built] Footer | Scroll to the bottom of any page. | "All rights reserved … Ewan © <current year>". | ☐ |

## F. Home dashboard (S-053, FE-29)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| PP1-090 | [built] Home loads | Sign in as provider1. | Header "Dashboard" + "Welcome, <store name>"; "Updated at HH:MM"; Refresh button; gear (widgets) button; store card, wallet card, store alerts, store performance, product images. Skeletons while loading. | ☐ |
| PP1-091 | [built] Store card | Look at the store card. | Store image (or a store icon placeholder), store name, Open/Closed badge matching Profile > Store "open" switch, address line, "Edit store" → `/profile/provider`. | ☐ |
| PP1-092 | [built] Wallet card matches the wallet page | Note the balance on the home wallet card; open Wallet > Transactions. | Same amount with 2 decimals and the currency (provider1: 300.00 SAR on fresh seed); buttons "Transactions" and "Withdraw" only (no "Charge"). | ☐ |
| PP1-093 | [built] Refresh keeps data on screen | Click Refresh. | Spinner on the button; figures stay visible; "Updated at" time changes. | ☐ |
| PP1-094 | [built] Home load error | Stop the API, reload `/`. | Error state "Could not load the dashboard" with Retry; start the API → Retry loads it. If the API stops after a first load, Refresh shows a red banner "could not refresh" and keeps old data. | ☐ |
| PP1-095 | [built] New-orders alert | provider1 has pending orders (seed) → look at Store alerts. | "New orders" card with count (shows "15+" when a full page), first 3 orders "#code — client" with totals; each opens the order; card action → `/orders?status=pending`. | ☐ |
| PP1-096 | [built] Low-stock alert | Make one of provider1's accepted products have quantity 5 (edit it in PP2 or Admin). Refresh home. | "Low stock" card lists it with "5 left" (≤ 10 units); quantity 0 shows "Out of stock" in red; item links to its edit form. | ☐ |
| PP1-097 | [built] All clear | Use a provider with no pending orders and no low stock (e.g. the newly registered QC store). | Alerts area shows the "all clear" state instead of cards. | ☐ |
| PP1-098 | [built] Onboarding checklist — new store | Sign in as the QC store from PP1-039 (no image, no map pin, no products). | "Set up your store" card: Store details ✓, Store photo ✗, Store location ✗, First product ✗, progress "1 of 4"; each "Finish" opens the right page. | ☐ |
| PP1-099 | [built] Onboarding completes / dismiss | Add store image + map pin (PP1-123/124) and one product; reload. Separately, on another new store click the × "Hide". | When all 4 steps are done the card disappears. Hide removes it for that account in this browser (survives reload). | ☐ |
| PP1-100 | [built] Store performance — ranges & figures | In "Store performance" switch 30 days / 12 weeks / 12 months. | KPI tiles Orders, Sales, Average order, Cancellation rate update for the range (with sparklines); the chosen range is remembered after reload. Cancelled/rejected orders count as orders but not as sales. | ☐ |
| PP1-101 | [built] Trend metric & status breakdown | Toggle the trend between Orders and Sales; look at "Order status". | Chart switches series; status breakdown lists every status with counts; clicking a status row opens `/orders?status=<that status>`. | ☐ |
| PP1-102 | [built] Top products / clients / cities / payment methods | Scroll the charts. | Ranked products (pieces + sales), client funnel, city treemap and payment-method split (Cash, Card, Wallet) with consistent colours; numbers agree with the orders list for the same period (spot-check one city). | ☐ |
| PP1-103 | [built] Product images strip | Look at "Your product images". | Up to 8 images; broken image → placeholder; "View all" → `/products`. Store with no products: empty state with "Add product" button. | ☐ |
| PP1-104 | [built] Widgets (gear) menu | Gear → hide "Wallet", hide the "Trend" part of Store performance; reload; then "Show all". | Hidden sections disappear (the store card takes the full width); counter shows hidden items; choice survives reload per user; Show all restores. Hiding everything shows "All sections are hidden" with a Show-all button. | ☐ |

## G. Profile: account, store data, password (S-029)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| PP1-110 | [built] Profile tabs | Open `/profile`. | Header "Profile"; tabs Account · Store · Password (active tab highlighted) + Logout; account form prefilled with provider1's name, e-mail, +966 phone and avatar. | ☐ |
| PP1-111 | [built] Update name & e-mail | Change name to `Provider One QC`, e-mail to `provider1.qc@ewan.test` → Save. | Toast "saved"; top-bar name/e-mail update without reload. Restore the original values after. | ☐ |
| PP1-112 | [built] Account validation | Name `P` → Save; e-mail `x@` → Save; phone `5100` → Save. | Inline "3–250 characters", "invalid e-mail", "exactly 9 digits"; nothing sent. | ☐ |
| PP1-113 | [built] E-mail used by another account | E-mail `provider2@ewan.test` → Save. | Error toast "e-mail already taken"; data unchanged after reload. | ☐ |
| PP1-114 | [built] Avatar upload | Click the avatar circle, pick a JPG < 2 MB → Save. Then try a `.webp` / `.gif`. | JPG: new avatar shown in the form and top bar after save. WEBP/GIF: not selectable (picker accepts PNG/JPEG only). | ☐ |
| PP1-115 | [built] Unsaved-changes guard | Edit the name, then click "Orders" in the sidebar. | Browser/app confirm "you have unsaved changes"; Cancel keeps you on the form; OK leaves without saving. | ☐ |
| PP1-116 | [built] Change login phone | Change phone to an unused 9-digit number `512340001` → Save; log out; sign in with the new phone. | Saved; the note under the field explains it is the sign-in phone; sign-in works with the new phone only. Restore `510001000` after. | ☐ |
| PP1-117 | [built] Store tab prefilled | Open `/profile/provider`. | Store image, store name, store e-mail, store phone (+code), Country/City/District preselected, address, landmark, map pin, read-only category chips (main · subs) with "Open categories", Open/Closed switch. | ☐ |
| PP1-118 | [built] Update store name / address / landmark | Store name `Provider One Store QC`, address `Olaya St 10`, landmark `Near the mall` → Save. | Toast "saved"; home store card shows the new name/address after refresh. | ☐ |
| PP1-119 | [built] Store field validation | Store name `AB`; address empty; address 226 chars; landmark `X`. | Inline errors: name 3–250; address required / 2–225; landmark 2–225. | ☐ |
| PP1-120 | [built] Store location pickers (FE-5) | Change Country → City and District become disabled ("choose country first" / "choose city first"); pick a city → districts of that city only → Save. | Saved; reopening the tab shows the new city/district. | ☐ |
| PP1-121 | [partial] Change the store phone to another Saudi number | Store phone → `512340099` (9 digits, unused) → Save. | **Expected:** saved (Saudi numbers are 9 digits, as at sign-up). **Actual:** inline/API error "10–23 digits" — a changed store phone must have 10–23 digits (F212). Saving without touching the phone works (the phone is only sent when changed). | ☐ |
| PP1-122 | [built] Store open / closed switch | Turn the switch to Closed → Save; check home. | Home store badge "Closed"; client app shows the store as closed (integration PP1-I08). Switch back to Open. | ☐ |
| PP1-123 | [built] Store image | Upload a PNG store image → Save. | New image on the store tab and the home store card; onboarding "Store photo" step ticks. | ☐ |
| PP1-124 | [built] Map pin | Drag the map pin to a new spot → Save; reopen the tab. | Pin stays at the new spot; onboarding "Store location" ticks (needs address + pin). | ☐ |
| PP1-125 | [built] Store e-mail used by another store | Store e-mail = provider2's store e-mail → Save. | Error toast "already taken"; unchanged after reload. | ☐ |
| PP1-126 | [built] Change password — happy path | `/profile/reset-password`: current = demo password, new `Qc#Pass2026`, confirm same → Save. Log out; sign in with the new password. | Toast "password changed"; form clears; new password works, old fails. Change it back afterwards. | ☐ |
| PP1-127 | [built] Change password — wrong current | Current `Wrong#1234`, new `Qc#Pass2026` ×2 → Save. | Error toast from the API ("old password is incorrect"); password unchanged. | ☐ |
| PP1-128 | [built] Change password — client checks | New = current; new `qcpass`; confirm differs; all empty. | Inline errors: "must differ from the current password", strength rule, "passwords do not match", required messages; nothing sent. | ☐ |
| PP1-129 | [gap] Delete my account | Look for a "Delete account" action in Profile. | Not present (API `DELETE delete_my_account` exists — F210). Intended: confirm dialog → account soft-deleted → signed out. | ☐ |
| PP1-130 | [gap] Notification preference & extra phone | Look for a "receive notifications" switch and "add phone / verify phone" in Profile. | Not present (API `is_allow_notification`, `add_phone`, `verify_phone` exist — F210). | ☐ |

## H. Notifications (S-051, FE-27)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| PP1-140 | [built] Bell badge | Sign in as provider1 (has seeded notifications). | Bell shows a red count of notifications not yet opened in this browser (99+ cap); if none are "unread" it shows the total in grey. A spinner shows only before the first count. | ☐ |
| PP1-141 | [built] Bell panel & infinite scroll | Click the bell. | Panel slides in with the latest notifications (icon, title, body, time, sender); scrolling to the bottom loads the next page; Esc or × closes it and focus returns to the bell. | ☐ |
| PP1-142 | [built] Open from the bell — product verification | Click a "Product verification" notification in the panel. | Panel closes; opens the product's details page (see F214 for what it shows); badge count drops by one. | ☐ |
| PP1-143 | [partial] Open from the bell — new order / client cancel / return request | Place an order for provider1 in the client app (or have client cancel one). Click that notification in the bell. | **Expected:** opens `/orders/show/<id>`. **Actual:** these arrive with type "client", which the portal does not know: shown as a generic "Management" notice, clicking opens the notification detail with no "Open order" button (F205). | ☐ |
| PP1-144 | [built] Notifications page list | Sidebar > Notifications. | Header + "Delete all"; note "notifications are marked read when opened"; count "N notifications"; rows with type icon/label, title, body, date, unread dot; eye (view) and trash per row; pagination (20 per page). | ☐ |
| PP1-145 | [built] Pagination | With > 20 notifications click page 2. | URL gets `?page=2`; the next 20 rows load. | ☐ |
| PP1-146 | [built] Notification details | Click the eye on a row. | `/notifications/show/<id>`: breadcrumbs, full text, tiles Type / Received at / Read at / Sender ("System" when none); "Delete" and, for order/product types, "Open order/product". | ☐ |
| PP1-147 | [built] Delete one | On the list click trash on one row → confirm. | Confirm dialog; success toast; row disappears; count and bell update. Cancel in the dialog keeps it. | ☐ |
| PP1-148 | [built] Delete from details | On a details page click Delete → confirm. | Toast; back on `/notifications`; the item is gone. | ☐ |
| PP1-149 | [built] Delete all | Click "Delete all" → confirm. | Confirm with warning text; toast; empty state "No notifications"; bell badge disappears; "Delete all" button hides. | ☐ |
| PP1-150 | [built] Open another account's notification | As provider1 open `/notifications/show/<id of a notification of provider2>` (id from provider2's session). | Error state "could not load the notification" (not found); no data of provider2 shown. | ☐ |
| PP1-151 | [built] Admin broadcast reaches providers | In Admin portal send a notification to "providers" (title `QC notice`, body `Hello providers`). Refresh the provider portal. | Bell count increases; item "QC notice" with type "Management", no open-link; details show sender = the admin. | ☐ |
| PP1-152 | [built] Unread is per browser | Open notification X in browser A; in browser B (same account) open the bell. | Browser B still shows X as unread (read state is kept per browser because the API marks all read when the list loads — F211). | ☐ |
| PP1-153 | [built] Load error | Stop the API, open `/notifications`. | Error state with Retry. | ☐ |

## I. Wallet: movements & withdrawal request (S-049, S-050, FE-25/26)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| PP1-160 | [built] Wallet page | Sign in as provider1 → Wallet > Transactions. | Balance card 300.00 SAR (fresh seed); "Withdraw" primary button; Export button; movements list newest first with type (Deposit/Withdrawal), signed amount, before/after balance, date · time; filter chips All (2) · Deposits (1) · Withdrawals (1). No "Charge" button. | ☐ |
| PP1-161 | [built] Filter chips | Click "Deposits", then "Withdrawals", then "All". | List narrows to that type; chip counts stay; empty type shows "no movements of this type". | ☐ |
| PP1-162 | [built] Export movements | Click Export (with "Withdrawals" filter active). | A CSV `wallet-transactions-<date>.csv` downloads with columns Id, Date, Time, Type, Amount (withdrawals negative), Balance before, Balance after, Currency — only the filtered rows; success toast with the row count. | ☐ |
| PP1-163 | [built] Empty wallet | Sign in as the new QC store (PP1-039). | Balance 0.00; empty state "No movements yet"; Export hidden. | ☐ |
| PP1-164 | [built] Balance / list load errors | Stop the API and reload the page. | Balance: red "could not load balance" + Retry link; list: error state + Retry. | ☐ |
| PP1-165 | [built] Withdrawal form layout | Click Withdraw (`/wallet/withdrawals-form`). | Breadcrumbs; section 1 Amount + "Available: 300.00 SAR"; section 2 Bank name*, Account number*, IBAN*, Branch, City; review note; Cancel and "Send request". | ☐ |
| PP1-166 | [built] Required fields | Send with everything empty. | Inline required errors on Amount, Bank name, Account number, IBAN; Branch/City optional. | ☐ |
| PP1-167 | [built] Amount boundaries | Amount `0`, `0.5`, `-10`, `abc`, then `1`. | 0/0.5/−10: "minimum 1"; text: "enter a valid amount"; 1 accepted by the form. | ☐ |
| PP1-168 | [built] Amount above balance (client check) | provider1 (balance 300): amount `300.01` → Send. | Inline "amount is above your balance (300.00)"; nothing sent. Amount exactly `300` passes the form. | ☐ |
| PP1-169 | [built] Text length 225 | Bank name of 226 characters. | Inline "too long (max 225)". | ☐ |
| PP1-170 | [built] Happy path | provider1: amount `50`, bank `Al Rajhi`, account `1234567890`, IBAN `SA0380000000608010167519`, branch `Olaya` → Send request. | Toast "your withdrawal request is under review"; back on Wallet; **balance unchanged** (300.00) and no new movement — the money moves only when the admin accepts (FE-25 #3). | ☐ |
| PP1-171 | [built] Second request while one is pending | provider2 (has a pending request): amount `10` with valid bank data → Send. | Error toast "you have another withdrawal request still pending"; stays on the form. | ☐ |
| PP1-172 | [built] Amount above balance refused by the API | Open the form, then (in Admin) debit provider1 so the balance drops below 100; back in the still-open form send amount `100`. | Error toast "no balance for this withdrawal" from the API. | ☐ |
| PP1-173 | [built] Account number with letters/spaces | Account number `SA 12 AB` → Send (other fields valid, no pending request). | Accepted (provider rule: text up to 225). | ☐ |
| PP1-174 | [built] Unsaved guard & cancel | Type an amount, click Cancel. | Confirm "unsaved changes"; OK returns to Wallet. After a successful send no prompt appears. | ☐ |
| PP1-175 | [gap] My withdrawal requests & their status | After PP1-170 look for the request (status, reject reason) anywhere in the portal. | No list of requests or their status/reason exists (F206). Intended: a "My requests" list with Pending/Accepted/Rejected + reason. | ☐ |
| PP1-176 | [gap] Charge (top-up) wallet | Open `/wallet/charge-form`. | 404 page — top-up hidden until the backend verifies payments (FE-25 #1; API `POST charge` exists, no UI). | ☐ |

## J. Account kinds & other stores' data (no staff roles in this portal)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| PP1-180 | [built] Every provider sees the same menus | Sign in as provider1, then provider3. | Identical sidebar, quick dock and home sections (no per-user permissions). | ☐ |
| PP1-181 | [partial] Client account (see PP1-013) | Sign in with client1. | Must be refused; actually routed to the store form (F201). | ☐ |
| PP1-182 | [partial] Staff account (see PP1-015) | Sign in with superadmin `510000001` and accountant `510000003`. | Refused; generic "Sign-in failed" toast (F202). | ☐ |
| PP1-183 | [built] Access-denied page | Open `/402`. | "Access denied" (403) page with Home and Back buttons (this is where any API 403 lands while signed in). | ☐ |
| PP1-184 | [built] Data isolation — wallet & profile | Signed in as provider1 compare Wallet and Profile with provider2's values (from Admin). | Only provider1's own balance, movements, profile and store are shown. | ☐ |

## K. Language & RTL

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| PP1-190 | [built] Default language | Clear cookies; open `/auth/login`. | Arabic, right-to-left layout. | ☐ |
| PP1-191 | [built] Switch on the auth pages | On `/auth/login` click the language button ("English"). | Page reloads in English, left-to-right; choice kept in a cookie for later visits. | ☐ |
| PP1-192 | [built] Switch when signed in | Top bar language button. | Page reloads in the other language; sidebar moves to the other side; icons/arrows mirror; numbers and phone numbers stay left-to-right. | ☐ |
| PP1-193 | [built] API messages follow the language | In English trigger PP1-171 (pending request); switch to Arabic and repeat. | Toast text in English, then Arabic (backend messages use the app language). | ☐ |
| PP1-194 | [partial] Pending-revision message not translated | Arabic UI; edit a product that already has a pending revision (PP2). | Toast shows the API's English-only sentence (F213). | ☐ |
| PP1-195 | [partial] Stored account language after switching | Switch the portal Arabic → English; in Admin open provider1's details (or DB) and check the account language; trigger a push (admin approves a product). | **Expected:** account language = English. **Actual:** the switch saves the language being left (Arabic) — F208; push texts use it. | ☐ |
| PP1-196 | [built] Mixed-direction text | Arabic UI with an English store name (and vice versa). | Welcome line keeps the name intact (isolated), no reversed punctuation. | ☐ |
| PP1-197 | [built] Dates and numbers per language | Compare the wallet page in both languages. | Dates/month names in the UI language; amounts with 2 decimals; Arabic UI may use Arabic digits consistently. | ☐ |

## Integration with other screens

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| PP1-I01 | [built] Withdrawal request → Admin Withdrawals | After PP1-170, sign in to the Admin portal as accountant → Withdrawals. | A new Pending request from provider1 for 50.00 SAR with the bank data entered (IBAN, bank, account, branch). No admin bell notification for a provider request (F228). | ☐ |
| PP1-I02 | [built] Admin accepts → balance here | Admin (accountant) accepts the request from PP1-I01. Refresh the provider Wallet. | Balance 250.00 (300 − 50); a new "Withdrawal" movement 50.00 with before 300 / after 250; home wallet card shows 250.00. No notification arrives in the provider bell (F207). | ☐ |
| PP1-I03 | [built] Admin rejects with reason → balance unchanged | Send another request (amount 20); admin rejects it with reason `IBAN mismatch`. Refresh Wallet. | Balance unchanged; no movement; the reason is visible only in Admin (F206/F207). A new request can now be sent (no pending one). | ☐ |
| PP1-I04 | [built] Admin accept with insufficient balance | Provider sends a request for 200; before admin acts, admin debits provider1's wallet by 150 (Admin > Providers > provider1 > wallet); admin accepts. | Admin gets "User balance is not enough"; the request stays pending; provider balance unchanged (FE-26 #3). | ☐ |
| PP1-I05 | [built] Admin top-up/debit → wallet here | Admin > Providers > provider3 > wallet: add 100. Refresh provider3's Wallet. | Balance +100 with a "Deposit" movement. | ☐ |
| PP1-I06 | [built] Finished order does not credit the wallet (FE-21 #4) | Note provider1's balance; move one of its delivered orders to Finished (PP2); refresh Wallet. | Balance unchanged (earnings go to the vendor ledger, not the wallet). | ☐ |
| PP1-I07 | [built] Admin edits store data → Profile here | Admin > Providers > provider3 > edit store name `Store Three QC`. Refresh provider3's Profile > Store and Home. | New name on both. | ☐ |
| PP1-I08 | [built] Store closed → client app | PP1-122 (Closed). Open the store in the Flutter client app. | The store shows as closed (and its products cannot be ordered per client rules). | ☐ |
| PP1-I09 | [built] District in use cannot be deleted (FE-5) | Admin > Districts: delete the district provider1's store uses. | Refused with an error toast; provider1's Profile > Store still shows its district. | ☐ |
| PP1-I10 | [built] Admin deletes provider → signed out (FE-2) | See PP1-063. | Provider lands on login at the next action. | ☐ |
| PP1-I11 | [built] New registration visible to Admin | After PP1-039 open Admin > Providers. | "QC Store" appears with its store data, categories and wallet 0. | ☐ |
| PP1-I12 | [built] Product approval notification | Admin approves one of provider1's pending products (Admin > Products verification). | Provider bell shows "Product verification approved" with the product name (opens the product — F214). | ☐ |

## Gaps / partials

- **No live UI (backend exists):** delete my account (`DELETE delete_my_account`), notification on/off (`is_allow_notification`), add/verify extra phone (`add_phone`, `verify_phone`), header counters (`count_of_values`), wallet top-up (`POST charge`, hidden on purpose FE-25), help pages (`about`, `terms`, `policy`, `contact`) — F210.
- **Missing feature:** list of own withdrawal requests with status/reject reason (F206); notification to the provider on withdrawal decisions (F207).
- **Partial:** password reset blocked for 9-digit Saudi numbers (F200); client accounts routed into store registration (F201); staff refusal message lost (F202); banned-while-signed-in keeps working (F203); store-phone change rule 10–23 digits (F212); "client"-type notifications not linked (F205); language saved as the old one (F208).
- **Excluded (not live):** charge form `/wallet/charge-form` (route removed), old deals/wholesalers screens (PN-1..PN-3, not routed on this branch).

## Known limitations (findings F200–F213, F228)

| Finding | Severity | Type | Side | Description | Cases |
|---|---|---|---|---|---|
| F200 | High | Bug | BE | Password reset cannot be finished for Saudi providers: the check-code step requires a 10–23-digit phone, so every 9-digit 966 number is refused (kept from Laravel, recorded in S-028). | PP1-054, PP1-058 |
| F201 | High | Bug | both | Signing in to the provider portal with a client account (any account without a store) answers "complete your registration" with a usable token; the portal opens the store form and completing it turns the client account into a provider (no account-type check, banned clients included). | PP1-013, PP1-014, PP1-181 |
| F202 | Low | Bug | FE | Staff sign-in attempt: the API answers HTTP 200 `fail` with "admin account" text, but the page reads a token from empty data and shows only the generic "Sign-in failed" toast. | PP1-015, PP1-182 |
| F203 | Medium | Design-convention | BE | Ban / deactivation is checked only at sign-in; a provider banned while signed in keeps a working session until logout (kept from Laravel). | PP1-064 |
| F204 | Low | Design-convention | FE | Sign-in errors use HTTP 402/403, which the global axios handler maps to the "Too many requests" / "Access denied" pages; on the login page the route guard bounces back so only a flicker is visible. | PP1-005 |
| F205 | Medium | Bug | FE | Notifications of type `client` (new order, client cancel, return request) are not recognised by the portal: shown as "Management" with no link to the order. | PP1-143 |
| F206 | Medium | Missing feature (gap) | both | The provider cannot see their withdrawal requests, their status or the reject reason anywhere in the portal. | PP1-175, PP1-I03 |
| F207 | Low | Missing feature (gap) | BE | Accepting/rejecting a withdrawal sends no notification to the provider. | PP1-I02, PP1-I03 |
| F208 | Low | Bug | FE | The language button posts the *current* language to `update_lang` before switching, so the account keeps the language being left (used for push texts). | PP1-195 |
| F209 | Low | Design-convention | FE | Login offers phone only (numeric field); the API also accepts e-mail login. | PP1-007 |
| F210 | Low | Missing feature (gap) | FE | No UI for delete account, notification preference, extra phone, counters, help pages. | PP1-129, PP1-130 |
| F211 | Low | Design-convention | both | The API marks all notifications read when the list loads; "unread" is therefore tracked per browser and differs across devices. | PP1-152 |
| F212 | Medium | Bug | BE | Store phone: sign-up requires the country's digit count (966 = 9), but a changed store phone on Profile > Store must have 10–23 digits, so a Saudi store cannot change its phone. | PP1-121 |
| F213 | Low | Design-convention | BE | "This product has pending changes…" refusal is an English literal even in Arabic (kept from Laravel). | PP1-194 |
| F228 | Low | Design-convention | BE | A provider's withdrawal request notifies no staff (only client requests do); admins learn of it only from the Withdrawals list. | PP1-I01 |

## Traceability

| Feature / endpoint (METHOD path) | Story | Case IDs | Status (COVERED / PARTIAL / GAP) |
|---|---|---|---|
| POST /api/provider/login | S-028 | PP1-001..019, 180..182 | PARTIAL (F201, F202, F204) |
| POST /api/provider/first_step_for_register | S-028 | PP1-020..028 | COVERED |
| POST /api/provider/verify | S-028 | PP1-029..033, PP1-011 | COVERED |
| POST /api/provider/resend_code | S-028 | PP1-034 | COVERED |
| POST /api/provider/edit_number | S-028 | PP1-035, PP1-036 | COVERED |
| POST /api/provider/second_step_for_register | S-028 | PP1-037..046, PP1-012 | COVERED |
| GET /api/provider/category_tree | S-022/S-034 | PP1-037, PP1-043 | COVERED |
| GET /api/provider/countries | S-016 | PP1-002, PP1-037, PP1-120 | COVERED |
| GET /api/provider/country/{country_id}/cities | S-017 | PP1-037, PP1-038, PP1-120 | COVERED |
| GET /api/provider/city/{city_id}/districts | S-018 (FE-5) | PP1-037, PP1-046, PP1-120 | COVERED |
| POST /api/provider/forgot_password | S-028 | PP1-050..053 | COVERED |
| POST /api/provider/check_code | S-028 | PP1-054..056 | PARTIAL (F200) |
| POST /api/provider/reset_password | S-028 | PP1-057..059 | PARTIAL (blocked by F200 for 966) |
| POST /api/provider/logout | S-028 | PP1-060..062, PP1-065 | COVERED |
| (any) 401 → login, deleted account | FE-2 | PP1-019, PP1-063, PP1-I10 | COVERED |
| GET /api/provider/profile | S-029 | PP1-074, PP1-110 | COVERED |
| POST /api/provider/profile | S-029 | PP1-111..116 | COVERED |
| GET /api/provider/provider_data | S-029 | PP1-117 | COVERED |
| POST /api/provider/provider_data | S-029 | PP1-118..125 | PARTIAL (F212) |
| POST /api/provider/edit_password | S-029 | PP1-126..128 | COVERED |
| POST /api/provider/update_lang | S-029 | PP1-192, PP1-195 | PARTIAL (F208) |
| DELETE /api/provider/delete_my_account | S-029 | PP1-129 | GAP (no live UI, F210) |
| POST /api/provider/is_allow_notification | S-029 | PP1-130 | GAP (no live UI) |
| POST /api/provider/add_phone | S-029 | PP1-130 | GAP (no live UI) |
| POST /api/provider/verify_phone | S-029 | PP1-130 | GAP (no live UI) |
| GET /api/provider/count_of_values | S-029 | — | GAP (no live UI) |
| GET /api/provider/home | S-053 (FE-29) | PP1-090..094, 098..099, 103..104 | COVERED |
| GET /api/provider/orders (alerts, charts, search) | S-045 | PP1-095, 097, 100..102, 077..078 | COVERED |
| GET /api/v2/provider/own_products (alerts, onboarding, search) | S-035 | PP1-096, 098, 078 | COVERED |
| GET /api/provider/notifications | S-051 (FE-27) | PP1-140, 141, 144, 145, 152, 153 | COVERED |
| GET /api/provider/notifications/{notification} | S-051 | PP1-142, 146, 150 | COVERED |
| DELETE /api/provider/notifications/{notification} | S-051 | PP1-147, PP1-148 | COVERED |
| DELETE /api/provider/delete_all_notifications | S-051 | PP1-149 | COVERED |
| Notification type routing (client / provider / product_verification / management) | S-051 | PP1-142, 143, 151, I12 | PARTIAL (F205) |
| GET /api/provider/wallet_transations | S-049 | PP1-160, 164, 165 | COVERED |
| GET /api/provider/all_transations | S-049 | PP1-160..164 | COVERED |
| POST /api/provider/withdrawals | S-049/S-050 (FE-25/26) | PP1-165..174, I01..I04 | COVERED |
| POST /api/provider/charge | S-049 (FE-25) | PP1-176 | GAP (hidden on purpose) |
| GET /api/provider/about, terms, policy; GET/POST contact | S-0xx help | — | GAP (no live UI) |
| Shell: sidebar, quick dock, global search, error pages | UI | PP1-070..083 | COVERED (PP1-079 PARTIAL, F214) |
| Language / RTL | all | PP1-190..197 | PARTIAL (F208, F213) |
