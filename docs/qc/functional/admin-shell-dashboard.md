# Functional Tests — Admin Dashboard: Shell, Sign-in, Home, Notifications, Profile, Error pages

## Story objective (what we're verifying)

The Vue admin "unified shell" is what every staff member (superadmin, admin, accountant, or any custom role) sees around
every screen: the **sign-in page**, the **side bar** (menu), the **top bar** (global search, language switch, notifications
bell, profile menu), the floating **quick-actions dock**, the **Home dashboard** (operational alerts, KPI cards, platform
analytics charts, orders-by-status, platform commission, partners), the **Notifications** inbox and **Send notification**
form, the **Profile** (account details, change password), and the shared **error pages** (Access denied, Too many
requests, Page not found, Something went wrong). Since the .NET rewrite the dashboard API refuses anything a staff role
is not allowed to do (FE-1); the shell itself **does not hide anything by role** (see F300), so a refusal shows up as the
**Access-denied page** after the click. Laravel's old Blade web routes are retired (FE-30) and are checked here as API
fallback rows.

**Screens / routes** (Vue admin, branch `feature/ui-unified-shell`):

| Screen | How to reach it | Route |
|---|---|---|
| Sign in | open the admin URL while signed out | `/auth/login` |
| Home dashboard | side bar "Home" / logo | `/` |
| Global search | top bar search field (or press `/`) | (overlay on any page) |
| Quick-actions dock | floating icons on the edge opposite the side bar (phones: lightning button) | (overlay on any page) |
| Notifications bell panel | top bar bell | (overlay on any page) |
| Notifications inbox | Marketing > Notifications | `/notifications` (`?type=unread|read`, `&page=`) |
| Notification details | inbox "eye" icon, or a bell item without a target page | `/notifications/show/:id` |
| Send notification | inbox "Send notification" / side bar "+" next to Notifications / quick dock | `/notifications/form` |
| Saved views (filter bookmarks) | Orders list toolbar | `/orders` |
| Profile — account | profile menu > View profile | `/profile` |
| Profile — change password | Profile page left menu | `/profile/reset-password` |
| Profile — provider info `[gap]` | URL-only (menu link commented out) | `/profile/provider` |
| Access denied (code 403) | shown automatically on any HTTP 403 | `/402` (sic) |
| Too many requests (code 429) | shown automatically on HTTP 402/429 | `/403` (sic) |
| Page not found (404) | any unknown in-app URL | e.g. `/no-such-page` |
| Something went wrong (500) | a page's code cannot be loaded | `/500?from=…` |

**Stories covered:** S-030 staff auth & profile, S-052 dashboard notifications, S-053 home statistics, S-054 web routes,
R-03 roles & permissions (enforcement), S-010 rate limiter, R-04 (deleted accounts). Handoffs: FE-1, FE-2, FE-28,
FE-29, FE-30.

**Tester notes / setup**
- Admin front-end: run `npm run dev` in `Ewan-Vue-Admin` (port **3032**, `http://localhost:3032`). It talks to the .NET
  API through `.env`: `VITE_BASE_URL=<api>/api/dashboard`, `VITE_BASE_URL_V2=<api>/api/v2/dashboard`,
  `VITE_GENERAL_URL=<api>/api` (point all three at the .NET API host, e.g. `http://127.0.0.1:8000`).
- Sign-in fields are **Email** and **Password** only (the phone field is commented out). Accounts:
  `superadmin@ewan.test`, `admin@ewan.test`, `accountant@ewan.test` — all with the demo password (see README).
- The app opens in **Arabic (RTL)** by default; the language button in the top bar switches and reloads (cookie
  `SAAS_DASHBOARD_LANG`).
- Staff have **no seeded notifications**. To give every staff member some: in the Flutter client app sign in as
  `client1@ewan.test`, place an order (every staff member gets an order notification) and request a wallet withdrawal
  (every staff member gets a withdrawal notification). Repeat a few times for paging cases (more than 20).
- "Access-denied page" below = the page with a large **403**, a lock icon, the title *You don't have access to this
  page* / *ليس لديك صلاحية للوصول إلى هذه الصفحة* (check exact Arabic text), and the buttons **Back to home** and **Go back**;
  the address bar shows `/402`.
- Several server messages are Laravel's raw translation keys (e.g. `dashboard/admin.role.created`) or Arabic text in
  the English UI; that is parity with Laravel (F308) — record the exact text you see.

> Run every row **through the UI**. Tags: `[built]` testable now · `[partial]` works but not as intended (note actual
> behaviour + finding) · `[gap]` not built / no UI (case written for when it is, or API fallback).
> Mark each row ✅/❌ in Result.

## A. Sign in

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD1-001 | `[built]` Superadmin signs in | Signed out, open `/auth/login` → Email `superadmin@ewan.test`, Password = demo password → **Sign in** | Button shows a spinner + "Signing in…" and is disabled; success toast with the server message (EN "login successfully"); Home dashboard opens; top bar shows the account name and email in the profile button | ☐ |
| AD1-002 | `[built]` Admin signs in | Same with `admin@ewan.test` | Signed in, Home dashboard loads fully (alerts, KPIs, charts) | ☐ |
| AD1-003 | `[built]` Accountant signs in | Same with `accountant@ewan.test` | Success toast; the app navigates to Home (what Home then does for this role: AD1-052) | ☐ |
| AD1-004 | `[built]` Both fields required | Leave Email and Password empty → **Sign in** | Inline "required" messages under both fields; no request sent; still on the sign-in page | ☐ |
| AD1-005 | `[built]` Password required | Email `admin@ewan.test`, Password empty → Sign in | Only the password "required" message; nothing sent | ☐ |
| AD1-006 | `[built]` Wrong password refused | Email `admin@ewan.test`, Password `Wrong-123` → Sign in | Error toast "Verify your data" (AR "تأكد من بياناتك"); stays on `/auth/login` (a very short flash of another URL is acceptable); DevTools > Application > Local Storage has **no** `token_ewan` | ☐ |
| AD1-007 | `[built]` Unknown e-mail refused | Email `nobody@ewan.test`, any password | Validation toast "The selected email is invalid." (Arabic equivalent in AR); not signed in | ☐ |
| AD1-008 | `[built]` Client credentials refused (FE-1) | Email `client1@ewan.test`, demo password | Same refusal as AD1-007 (only staff e-mails exist for this login); not signed in | ☐ |
| AD1-009 | `[built]` Provider credentials refused (FE-1) | Email `provider1@ewan.test`, demo password | Same refusal as AD1-007; not signed in | ☐ |
| AD1-010 | `[built]` Inactive manager refused | Precondition (AD2-071 + AD2-081): manager `qa.manager1@ewan.com` exists with **Active off**. Sign in with it | Error toast "The account is not activated" (AR "الحساب غير مفعل"); not signed in | ☐ |
| AD1-011 | `[gap]` Banned manager refused | No screen can ban a staff account (ask a developer to set `is_ban` on `qa.manager1@ewan.com` in the DB, Active on). Sign in with it | Error toast "Account Banned" (AR "الحساب محظور"); not signed in. **Gap:** no UI to ban staff | ☐ |
| AD1-012 | `[built]` Signed-in user cannot reopen sign-in | Signed in, type `/auth/login` in the address bar | Redirected to Home | ☐ |
| AD1-013 | `[built]` Signed-out user cannot open an inner page | Signed out, open `/orders` | Redirected to `/auth/login`; after signing in you land on **Home** (the route guard does not remember `/orders`; compare AD1-023) | ☐ |
| AD1-014 | `[built]` Double submit | Fill valid credentials → double-click **Sign in** quickly | One sign-in (one success toast); button disabled while sending | ☐ |
| AD1-015 | `[built]` E-mail typed with other letter case | Email `ADMIN@EWAN.TEST`, demo password | Record the result (sign-in or "The selected email is invalid"); either way no crash and a readable toast | ☐ |

## B. Sign out, session expiry, deleted / deactivated accounts

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD1-020 | `[built]` Sign out from the profile menu | Signed in as admin → top-bar profile button → **Logout** | Toast "Successfully logged out"; sign-in page; browser Back does not show inner pages (guard sends you to sign-in) | ☐ |
| AD1-021 | `[built]` Sign out from the Profile page | Profile (`/profile`) → left menu **Logout** | Same as AD1-020 | ☐ |
| AD1-022 | `[built]` A signed-out token is dead | Signed in, DevTools > Local Storage → copy the `token_ewan` value → sign out → paste the old value back as `token_ewan` → reload `/` | Requests are refused as not signed in; you are sent back to the sign-in page (token was revoked on logout) | ☐ |
| AD1-023 | `[built]` Session expiry returns to the last page | Signed in as admin, open Orders and pick the **Pending** tab (`/orders?status=pending`) → DevTools > Local Storage: change `token_ewan` to `expired-token` → reload the page | Sign-in page appears; sign in as admin → you are taken back to `/orders` (the page path is remembered; the `?status=pending` filter is not) | ☐ |
| AD1-024 | `[built]` Deleted manager is logged out (FE-2) | Precondition: manager `qa.temp@ewan.com` (any role, Active on). Sign in as it in a private window → in the normal window as superadmin delete it in Access > Admins → in the private window click any menu item / reload | Private window goes back to the sign-in page; signing in again with `qa.temp@ewan.com` is refused "The selected email is invalid." | ☐ |
| AD1-025 | `[partial]` Deactivated manager with an open session | Precondition: `qa.temp2@ewan.com` (role Admin) signed in in a private window. As superadmin edit it, switch **Active** off, Save. In the private window click Orders, then Home, then profile menu > **Logout** | **Actual (F305):** every page shows the Access-denied page; **Logout does nothing** (no toast, still "signed in") because the API answers 403 and the app only clears the session on 401. Recover by clearing site data. **Intended:** sent to sign-in with "The account is not activated" | ☐ |
| AD1-026 | `[built]` Deactivated manager cannot sign in again | Continue AD1-025: clear site data, sign in as `qa.temp2@ewan.com` | Toast "The account is not activated"; not signed in | ☐ |
| AD1-027 | `[built]` Re-activated manager signs in | As superadmin switch `qa.temp2@ewan.com` **Active** on → sign in with it | Signed in; Home loads | ☐ |

## C. Home dashboard (statistics, alerts, charts, widgets)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD1-030 | `[built]` Home loads | Sign in as superadmin | Skeleton first, then: title "Dashboard", subtitle "Welcome, <your name>", "Updated at hh:mm", **Refresh** and gear buttons; sections: Operational alerts, 4 KPI cards, Platform performance, Orders by status, Platform commission, Partners | ☐ |
| AD1-031 | `[built]` KPI "New orders" | Note the "New orders" value → open Orders > tab **Pending** | Value equals the Pending tab count (seed has pending orders, so > 0 and the card is amber) | ☐ |
| AD1-032 | `[built]` KPI "In progress" | Compare with Orders tabs **Preparing** + **In the way** | Value = Preparing + In the way counts | ☐ |
| AD1-033 | `[built]` KPI "Completed" | Compare with Orders tab **Finished** | Value = Finished count | ☐ |
| AD1-034 | `[built]` KPI "Active products" | Compare with Products > Verified products total | Values match (deleted products not counted) | ☐ |
| AD1-035 | `[built]` KPI links | Click "View" on each KPI card | New orders → `/orders?status=pending`; In progress → `/orders`; Completed → `/orders?status=finished`; Active products → `/products/accepted` | ☐ |
| AD1-036 | `[built]` Orders by status card | Read the card | Gauge with completion rate (delivered + finished vs all), legend completed / in progress / cancelled; 8 status rows (pending, preparing, in the way, delivered, finished, client cancel, provider cancel, provider reject) each with a count and link to `/orders?status=<key>`; a "Returned orders" row with its count | ☐ |
| AD1-037 | `[partial]` Orders "exit from the store" are not counted | Orders list: note the count of tab **Exit from the store** (seed has some). Compare the sum of the 8 Home status rows with the Orders "All" total | **Actual (F318):** the Home breakdown has no row for *exit from the store* (the statistics API has none), so its sum is lower than All by that count. Record both numbers | ☐ |
| AD1-038 | `[built]` Commission card periods (FE-29) | Read Platform commission | Three rows only: **Last week** (Mon–Sun dates of the previous week), **Last month** (previous month name), **Last 365 days** (date range) with 2 decimals; there is **no "Today/daily"** row (daily is always empty in the API, FE-29) | ☐ |
| AD1-039 | `[built]` Commission values plausible | Compare "Last 365 days" with the sum of app commission of finished orders of the last year (Orders > Finished, detail page price breakdown, a few orders) | Same order of magnitude; 0.00 shown (not blank) when a period has no finished orders | ☐ |
| AD1-040 | `[built]` Partners card | Read Partners | Clients "active / total" bar and Providers "active / total" bar (seed: 30 clients incl. 1 banned, 6 providers); "View all" → `/users` and `/providers` | ☐ |
| AD1-041 | `[built]` Refresh keeps numbers; random row ids harmless (FE-29) | Click **Refresh** 3 times, waiting for each to finish | Numbers stay on screen during refresh (no skeleton), "Updated at" changes, values identical each time, no duplicated or jumping cards | ☐ |
| AD1-042 | `[built]` Statistics load error | Stop the .NET API → reload Home | Error state "Couldn't load the dashboard" with **Retry**; start the API → Retry → dashboard loads. With numbers already shown, a failed Refresh shows a red "couldn't refresh" banner and keeps the old numbers | ☐ |
| AD1-043 | `[built]` Operational alerts | Read the alerts section | Up to three cards: **Pending orders** (count + first 3 orders "#code — store" with total, each opens the order), **Products awaiting review** (count + 3 oldest; "update" label for an edit waiting review; red when waiting ≥ 3 days), **Pending withdrawals** (count, "N waiting more than 3 days" in red); each card's button opens `/orders?status=pending`, `/products/pending`, `/withdrawals?status=pending` | ☐ |
| AD1-044 | `[built]` Analytics range | In Platform performance switch range Last 30 days → Last 12 weeks → Last 12 months | Figures, trend chart, top stores, top products, cities, payment methods redraw for each range; a range opened before shows at once (cached) then refreshes | ☐ |
| AD1-045 | `[built]` Analytics metric | Toggle the trend between sales and orders | Chart and caption switch; cancelled/rejected orders count as orders but not as sales | ☐ |
| AD1-046 | `[built]` Hide a section (gear) | Gear → switch off "Operational alerts" | Section disappears; gear shows badge "1"; reload → still hidden | ☐ |
| AD1-047 | `[built]` Hide a chart part | Gear → under Platform performance switch off "Trend" only | Only the trend chart disappears; other parts stay | ☐ |
| AD1-048 | `[built]` Hide everything / show all | Gear → switch off every section | Empty state "All sections are hidden" with **Show all**; click it → all sections back, badge gone | ☐ |
| AD1-049 | `[built]` Hidden sections are per user | As superadmin hide "Partners"; sign out; sign in as admin on the same browser | Admin still sees Partners; back as superadmin it is still hidden | ☐ |
| AD1-050 | `[built]` Admin Home | Sign in as admin | Same complete Home as superadmin (admin has orders, products, withdrawals, clients, providers) | ☐ |
| AD1-051 | `[built]` Client/provider token gets no statistics (FE-29) | See RB-002 (client token placed in the browser) | Home cannot load; Access-denied page | ☐ |
| AD1-052 | `[partial]` Accountant Home | Sign in as accountant | **Actual (F301):** Home starts loading, then the app jumps to the Access-denied page (the alerts/charts ask for products, which accountant may not read); **Back to home** loops back to Access denied. **Intended:** Home shows the sections the role may see (orders KPIs, withdrawals alert, partners) and hides the rest | ☐ |
| AD1-053 | `[partial]` Too many requests on Home | As superadmin click **Refresh** about 10 times within one minute (each refresh sends many order requests for the charts) | **Actual (F312):** once the API's 60-requests-per-minute limit is hit the app shows the **Access-denied** page (the API answers 403, not 429); the "Too many requests" page never appears. Record after how many clicks | ☐ |

## D. Global search (top bar)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD1-060 | `[built]` Open and minimum length | As superadmin press `/` (not inside a field) → type `D` → then `Dr` | `/` focuses the search; with 1 character nothing opens; with 2 characters "Searching…" then grouped results | ☐ |
| AD1-061 | `[built]` Order by code | Copy an order code from Orders (e.g. shown as `#AB12…`) → type it with the leading `#` | `#` is ignored; Orders group shows that order "#code — client name" with its status; Enter opens `/orders/show/<id>` | ☐ |
| AD1-062 | `[built]` Order by number | Type an existing order id with 2+ digits, e.g. `12` | Orders group includes order #12 (by id) | ☐ |
| AD1-063 | `[built]` Product partial name + "view all" | Type `Classic` | Products group: up to 4 products (name, code · store); a last line "View all N results" when more exist → opens `/products?keyword=Classic` | ☐ |
| AD1-064 | `[built]` Category | Type `Dress` | Categories group: "Dresses — in Women's Clothing"; click → `/categories/<women id>/sub-categories`; no "view all" line for categories | ☐ |
| AD1-065 | `[built]` Client by phone | Type `51010000` | Clients group with matching clients (name, +966 phone); "View all" → `/users?keyword=51010000` | ☐ |
| AD1-066 | `[built]` Provider by store name | Type `Fashion` | Providers group shows "Fashion House" store; click → `/providers/show/<id>` | ☐ |
| AD1-067 | `[built]` Arabic term | Type `فساتين` | Categories group finds Dresses (Arabic name shown when the UI is Arabic) | ☐ |
| AD1-068 | `[built]` No match | Type `zzqqxx` | "No results for "zzqqxx""; no groups | ☐ |
| AD1-069 | `[built]` Keyboard & closing | Type `Classic` → ↓ ↓ ↑ → Enter; then type again → Esc; then type → click outside | Highlight moves with arrows (wraps), Enter opens the highlighted result and clears the field; Esc clears and closes; clicking outside closes the panel | ☐ |
| AD1-070 | `[built]` Phone width | Narrow the window below 768 px | Search field becomes a magnifier icon; tapping opens the field over the top bar with an X to close | ☐ |
| AD1-071 | `[partial]` Accountant search | Sign in as accountant (open `/withdrawals` directly to avoid AD1-052) → type `Classic` in search | **Actual (F302, F300):** the search also asks for products/categories the role may not read → the app jumps to the Access-denied page while typing. **Intended:** only the allowed groups (orders, clients, providers) are searched | ☐ |

## E. Quick-actions dock and saved views

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD1-075 | `[built]` Dock contents | As superadmin on a wide screen look at the floating dock (edge opposite the side bar) | Lightning mark, a "review" group (Review pending products) and a "create" group (Add product, Add category, Add coupon, Add slider, Send notification), separated by lines; hovering shows each name | ☐ |
| AD1-076 | `[built]` Dock navigation | Click "Send notification" in the dock | `/notifications/form` opens; that dock icon is highlighted | ☐ |
| AD1-077 | `[built]` Collapse and remember | Click the dock's collapse chevron → reload | Dock shrinks to a small tab; after reload it stays collapsed; clicking the tab opens it again | ☐ |
| AD1-078 | `[built]` Phone dock | Narrow below 992 px → tap the round lightning button | A menu with the action names opens; choosing one navigates and closes the menu | ☐ |
| AD1-079 | `[partial]` Dock for accountant | Sign in as accountant (start at `/withdrawals`) → dock → **Add category** | **Actual (F300):** all six actions are offered; the form opens but saving (or loading its lists) ends on the Access-denied page. **Intended:** actions the role cannot use are hidden | ☐ |
| AD1-080 | `[built]` Save a view | Orders list → tab Pending → filter Client = client1 → **Save view** → name `Pending client1` → save | A bookmark chip "Pending client1" appears; Save view is now disabled with hint "already saved" | ☐ |
| AD1-081 | `[built]` Save disabled without filters | Orders with no filter | **Save view** disabled, hint "Apply a filter first" (check exact text) | ☐ |
| AD1-082 | `[built]` Apply a view | Clear all filters → click the chip | Pending + client1 filters return (address bar shows them), chip highlighted; page number not restored (always page 1) | ☐ |
| AD1-083 | `[built]` Views persist and are per user | Reload → chip still there; sign out, sign in as admin → Orders | Superadmin's chip survives reload; admin does not see it | ☐ |
| AD1-084 | `[built]` Remove a view | Click the chip's × | Chip removed; stays removed after reload | ☐ |
| AD1-085 | `[built]` Maximum 8 views (boundary) | Save 8 different filter combinations → try a 9th | 8 chips saved; the 9th is not added (no message — record) | ☐ |

## F. Notifications bell (top bar)

Precondition for F and G: the signed-in staff account has notifications (see tester notes), some unread.

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD1-090 | `[built]` Unread badge | Sign in as superadmin; note the bell badge; compare with Notifications > tab Unread count | Red badge = total unread (from the unread-count call, not just page 1); above 99 it shows "99+" | ☐ |
| AD1-091 | `[built]` Badge when nothing unread | Mark all as read (AD1-103) → reload | Badge turns grey and shows the total number of notifications; with no notifications at all there is no badge | ☐ |
| AD1-092 | `[built]` Open the panel | Click the bell | Panel "Notifications" opens over a dark backdrop; newest first; each item: type icon + type label (Order / Withdrawal / Contact / New registration / Management), title, body (3 lines max), time, red "Unread" or green "Read" chip, trash icon | ☐ |
| AD1-093 | `[built]` Infinite scroll | With more than 20 notifications, scroll the panel to the bottom | A skeleton row shows and the next 20 are appended; at the last page no more requests | ☐ |
| AD1-094 | `[built]` Click marks read and opens the order | Click an **unread Order** notification | Panel closes; order detail `/orders/show/<id>` opens; badge decreases by 1; reopening the bell shows it "Read" | ☐ |
| AD1-095 | `[built]` Withdrawal notification target | Click a Withdrawal notification | `/withdrawals` opens | ☐ |
| AD1-096 | `[built]` Notification without a target page | Click a Management / Contact notification (or an order one when the order page is not allowed) | `/notifications/show/<id>` opens | ☐ |
| AD1-097 | `[built]` Delete from the panel | Bell → trash on an item → confirm | Confirmation "Delete this notification?"; success toast (server message); item disappears from the panel | ☐ |
| AD1-098 | `[built]` Close with Esc / backdrop | Open the bell → press Esc; open again → click the dark backdrop | Panel closes both ways; keyboard focus returns to the bell | ☐ |
| AD1-099 | `[built]` Empty panel | Staff account with no notifications (e.g. a new manager) → bell | "No notifications" / "You don't have any notifications yet" | ☐ |
| AD1-100 | `[built]` Own notifications only (FE-28) | A new client order notifies every staff member. As superadmin open that notification (now read) → sign in as admin | Admin's copy is still **unread** and admin's bell shows only admin's own notifications | ☐ |

## G. Notifications inbox, details, send

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD1-101 | `[built]` Inbox loads | Side bar Marketing > Notifications | Title "Notifications", tabs **All / Unread / Read** each with a count, hint line, "N notifications" total, rows with type, title, body, time, date, sender; row actions: mark read (unread rows only), view, delete | ☐ |
| AD1-102 | `[built]` Unread / Read filters | Click tab Unread, then Read, then All | Address bar `?type=unread` / `?type=read` / none; Unread shows only unread rows, Read only read rows; counts add up (Unread + Read = All) | ☐ |
| AD1-103 | `[built]` Mark one as read | Unread tab → envelope icon on a row | Row leaves the Unread tab; Unread count −1, Read +1; bell badge −1; no page reload | ☐ |
| AD1-104 | `[built]` Paging (20 per page) | With more than 20 notifications open All → page 2 | 20 rows on page 1, the rest on page 2; `?page=2` in the address bar | ☐ |
| AD1-105 | `[built]` Empty tab | Mark everything read → Unread tab | Empty state "No unread notifications" | ☐ |
| AD1-106 | `[built]` Details page | Eye icon on an unread Order row | Details: the notification card, tiles Type, Received at, **Read at** (now filled), Sender ("System" when none); buttons **Delete** and **Open order**; inbox and bell now show it read | ☐ |
| AD1-107 | `[built]` Unknown id | Open `/notifications/show/00000000-0000-0000-0000-000000000000` | Error state "Couldn't load the notification" with Retry (no Access-denied page) | ☐ |
| AD1-108 | `[partial]` Another staff member's notification (FE-28) | As superadmin open a notification, copy the id from the address bar → sign in as admin → open `/notifications/show/<that id>` | **Actual (F311):** the superadmin's notification opens for admin and is marked read (the API only checks it belongs to *a* staff account). **Intended (brief: own notifications only):** "Couldn't load the notification" | ☐ |
| AD1-109 | `[built]` Delete from the inbox | Trash on a row → confirm | Success toast; row removed; total −1; bell refreshed | ☐ |
| AD1-110 | `[built]` Delete from details | Details → Delete → confirm | Back to `/notifications`; the notification is gone | ☐ |
| AD1-111 | `[built]` Send form layout | Inbox → **Send notification** | Step 1 "Recipients": 4 radio cards All / Clients / Providers / Selected users with hints (All selected); Step 2 "Message": Title * with counter 0/200, Body *; live **preview** card; Cancel and **Review & send** | ☐ |
| AD1-112 | `[built]` Send to everyone | Audience All, Title `QA broadcast all`, Body `Hello from QA` → Review & send | Confirmation dialog: who receives it ("every client and provider"), the preview, warning "can't be undone"; **Send** → success toast (server message), back to the inbox. client1 (Flutter app) and provider1 (provider app) receive it with the same text in Arabic and English; no staff inbox gets it | ☐ |
| AD1-113 | `[built]` Send to clients only | Audience Clients, Title `QA clients only`, Body `Clients test` → send | client1 receives it; provider1 does not | ☐ |
| AD1-114 | `[built]` Send to providers only | Audience Providers, Title `QA providers only` → send | provider1 receives it; client1 does not | ☐ |
| AD1-115 | `[built]` Send to selected users | Audience Selected users → pick client1 and client2 → Title `QA two users` → Review | Dialog says it goes to **2** users; after Send only client1 and client2 receive it | ☐ |
| AD1-116 | `[partial]` Selected users lists clients only | Audience Selected users → open the picker, search `provider1` | **Actual (F316):** only clients are listed; a single provider cannot be targeted. Record | ☐ |
| AD1-117 | `[built]` Selected users required | Audience Selected users, pick nobody, fill title/body → Review | Inline "Choose at least one client"; no dialog | ☐ |
| AD1-118 | `[built]` Title required / trimmed | Title empty → Review; then Title `   ` (spaces only) → Review | "Title is required" both times; nothing sent | ☐ |
| AD1-119 | `[built]` Title length boundaries | Title `Hi` (2) → Review; `Hey` (3); 200 characters; try typing a 201st | 2 → "Title must be 3–200 characters"; 3 and 200 accepted; the field stops at 200 (counter 200/200) | ☐ |
| AD1-120 | `[built]` Body length boundaries | Body empty; `ok` (2); `yes` (3); paste 10 000 characters; paste 10 001 | Empty → required; 2 → "3–10000 characters"; 3 and 10 000 accepted; 10 001 → length error, nothing sent | ☐ |
| AD1-121 | `[built]` Cancel in the confirmation | Fill a valid form → Review → **Cancel** in the dialog | Dialog closes, form keeps the text, nothing sent | ☐ |
| AD1-122 | `[built]` Unsaved-changes guard | Type a title → click Home in the side bar | Browser confirm "You have unsaved changes…"; Cancel keeps you on the form; after a successful send no prompt appears | ☐ |
| AD1-123 | `[built]` Double click Send | In the confirmation double-click **Send** | Only one notification reaches client1 (button disabled while sending) | ☐ |
| AD1-124 | `[built]` Banned client included in "All" | Send to All → check client30 (banned) in the DB / app if it can open | Backend sends to every non-staff account, including banned client30 — record | ☐ |
| AD1-125 | `[built]` Old edit link | Open `/notifications/form/5` | The normal **Send** form opens (no editing of sent notifications exists) | ☐ |
| AD1-126 | `[partial]` Accountant send | Sign in as accountant → Notifications → Send notification → All, valid title/body → Send | **Actual (F300):** the Send button and form are offered; Send ends on the Access-denied page; nothing is sent. **Intended:** Send hidden for roles without `notifications.store` | ☐ |

## H. Profile and password

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD1-130 | `[built]` Open profile | As admin: profile button → **View profile** | `/profile`: left menu Account information / Change password / Logout; form prefilled: avatar, Name, Email, Gender, phone code +966 and phone | ☐ |
| AD1-131 | `[partial]` Save with the seeded e-mail | Change only Name to `Admin QA` → Save | **Actual (F310):** refused — the e-mail must look like `…@letters.com`, so `admin@ewan.test` fails ("The email format is invalid", check text). **Intended:** any valid e-mail. Continue with AD1-132 | ☐ |
| AD1-132 | `[built]` Save name + e-mail | Name `Admin QA`, Email `admin.qa@ewan.com` → Save | Success toast (Laravel raw key `app/driver.auth.personal_info_added_successfully`, F308); top bar and Home welcome show "Admin QA". **Sign in with the new e-mail from now on**; restore both values afterwards | ☐ |
| AD1-133 | `[built]` Name boundaries | Name empty → Save; `A` (1) → Save; `Al` (2) → Save | Empty → "Name is required"; 1 char → server "between 2 and 255"; 2 chars saved | ☐ |
| AD1-134 | `[built]` Phone digits for +966 | Phone `51000000` (8 digits) → Save; then `510000002` (9) | 8 digits refused with a phone-length message; 9 digits saved | ☐ |
| AD1-135 | `[built]` Gender required | Clear Gender → Save | "Gender is required" | ☐ |
| AD1-136 | `[built]` Avatar types | Pick a PNG → Save; then a JPG → Save; then a GIF → Save | PNG/JPG: preview + saved, the new picture shows in the top bar; GIF refused ("must be a file of type jpg, jpeg, png") | ☐ |
| AD1-137 | `[built]` E-mail already used | Precondition: manager `qa.manager1@ewan.com` exists. As admin set Email `qa.manager1@ewan.com` → Save | "The email has already been taken."; nothing saved | ☐ |
| AD1-138 | `[built]` Change password — required | Profile > Change password → Save with all empty | Inline required messages for Current, New and Confirm password | ☐ |
| AD1-139 | `[partial]` Wrong current password | Current `Wrong-123`, New `NewPass1`, Confirm `NewPass1` → Save | Refused; toast shows the raw key **`dashboard.incorrect_password`** (F308) instead of a sentence | ☐ |
| AD1-140 | `[built]` New password length | Current = demo password, New `12345` (5), Confirm `12345` → Save; then 6 characters | 5 → "must be at least 6 characters"; 6 → accepted | ☐ |
| AD1-141 | `[built]` Confirmation mismatch | New `NewPass1`, Confirm `NewPass2` | Inline "Passwords don't match"; nothing sent | ☐ |
| AD1-142 | `[built]` Change password succeeds | Valid current, New `QaPass-01`, Confirm same → Save | Toast "Profile data" (F308), form cleared; sign out; old password refused, `QaPass-01` works. Set the demo password back afterwards | ☐ |
| AD1-143 | `[partial]` Accountant profile | As accountant open `/profile` | **Actual (F304):** Access-denied page (the phone-code picker reads the dashboard countries list, which accountant may not read). `/profile/reset-password` works. **Intended:** own profile always opens | ☐ |
| AD1-144 | `[gap]` Provider information page | Open `/profile/provider` (URL-only; the menu link is commented out) | **Actual (F314):** endless loading skeleton (it calls `provider_data` and `categories` under `/api/dashboard`, which do not exist). Dead screen — exclude from runs | ☐ |

## I. Language / RTL

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD1-150 | `[built]` Arabic by default | Clear cookies → open the admin URL | Sign-in page in Arabic, right-to-left | ☐ |
| AD1-151 | `[built]` Switch language | Signed in, top bar language button | Page reloads in the other language; side bar, top bar, Home, tables, dates and toasts switch; layout flips (side bar on the right in Arabic); choice survives a reload | ☐ |
| AD1-152 | `[built]` Server messages follow the language | Wrong password (AD1-006) once in Arabic and once in English | AR "تأكد من بياناتك", EN "Verify your data" | ☐ |
| AD1-153 | `[built]` Statistics titles and numbers | Home in Arabic | Labels in Arabic; numbers and error codes use Latin digits; welcome sentence keeps an English name readable (no broken order) | ☐ |
| AD1-154 | `[built]` Error pages translated | Open `/no-such-page` in both languages | 404 title/description in the current language; the requested link shown left-to-right | ☐ |
| AD1-155 | `[built]` RTL details | Arabic: collapse the side bar, open the quick dock, the bell panel, the search panel | Chevrons/arrows point the right way; dock sits on the edge opposite the side bar; nothing overlaps or is cut off | ☐ |
| AD1-156 | `[built]` Broadcast text in both app languages | Send to All with an Arabic title `تجربة` | client1 sees the same text whether its app is in Arabic or English (one text stored for both) | ☐ |

## J. Error pages

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD1-160 | `[built]` Access-denied page | As admin click Access > Roles | Access-denied page: big "403", lock, title + description, **Back to home** and **Go back**; side bar and top bar stay. Address bar shows `/402` (F313: URL and code do not match) | ☐ |
| AD1-161 | `[built]` Go back / Back to home | On that page click **Go back**, then repeat and click **Back to home** | Go back returns to the previous page; Back to home opens Home | ☐ |
| AD1-162 | `[built]` Too-many-requests page | Open `/403` directly | Big "429", hourglass, "Too many requests", 60-second countdown ring; **Try again** disabled until 0; at 0 it returns to the previous page (or Home) automatically | ☐ |
| AD1-163 | `[built]` Countdown stops when you leave | On `/403` click **Back to home** at 50 s → wait 60 s | You stay on Home (no late jump back) | ☐ |
| AD1-164 | `[built]` 404 inside the app | Open `/orders/abc/def` and `/no-such-page` | "Page not found" with the requested link shown, Back to home (and Go back when there is history) | ☐ |
| AD1-165 | `[built]` 404 while signed out | Signed out, open `/no-such-page` | Sign-in page (inner pages need sign-in) | ☐ |
| AD1-166 | `[built]` 500 when a page cannot load | Signed in on Home → DevTools Network: Offline → click a menu item not visited yet (e.g. Coupons) | Full-screen "Something went wrong" with **Try again** and Home; go Online → Try again → Coupons opens (full reload of `from`) | ☐ |

## K. Retired web routes (API fallback, FE-30)

No screen calls these; check them in a browser tab / API tool against the .NET API host (not the Vue app).

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD1-170 | `[gap]` `/test` still answers | Browser: `<api host>/test` | Plain page with the text `true` | ☐ |
| AD1-171 | `[gap]` API host root retired | Browser: `<api host>/` | JSON `{"status":"fail","message":"الصفحة غير موجودة","data":null}`, HTTP 404 (Laravel used to redirect into a 500) | ☐ |
| AD1-172 | `[gap]` Old Blade login retired | Browser: `<api host>/dashboard/login` | Same JSON 404 | ☐ |
| AD1-173 | `[gap]` Old password/activation pages retired | Browser: `<api host>/password/reset`, `<api host>/password/reset/abc`, `<api host>/activate/abc` | Same JSON 404 for each | ☐ |
| AD1-174 | `[gap]` Old POST routes retired | API tool: POST `<api host>/logout`, `/setPassword`, `/password/email`, `/broadcasting/auth` | Each answers the JSON 404 (not 419/200) | ☐ |
| AD1-175 | `[gap]` Dashboard sign-in still works | After AD1-172 sign in through the Vue admin | Works (it uses `/api/dashboard/login`) | ☐ |

## L. Roles in this area (summary; full matrix in admin-role-matrix.md)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD1-180 | `[built]` Admin uses the whole shell | As admin: Home, search `Classic`, bell, inbox, send to Clients, profile, change password | Everything works (no Access-denied page) | ☐ |
| AD1-181 | `[built]` Accountant notifications | As accountant (start at `/notifications`): tabs, mark read, view, delete own notification | All work (own notifications are allowed to every staff member) | ☐ |
| AD1-182 | `[built]` Accountant password | As accountant `/profile/reset-password` → change and restore password | Works | ☐ |
| AD1-183 | `[partial]` Menu not filtered by role | As accountant look at the side bar and the quick dock | **Actual (F300):** every menu group (Catalog, Settings, Access…) and every dock action is visible. **Intended (FE-1 recommendation):** only allowed items | ☐ |

## M. Integration with other screens

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD1-190 | `[built]` New order reaches the shell | Note Home "New orders" and the bell badge → in the Flutter app client1 places an order (cash) → Refresh Home, reopen the bell | New orders +1; Pending-orders alert lists the order first; bell badge +1 with an Order notification that opens the order | ☐ |
| AD1-191 | `[built]` Product submitted for review | In the provider portal provider1 adds a product → Home Refresh | "Products awaiting review" +1 and the product is listed; global search by its name finds it | ☐ |
| AD1-192 | `[built]` Withdrawal request | client1 requests a wallet withdrawal in the app → Home + bell | Pending-withdrawals alert +1; Withdrawal notification in the bell; accept it in Withdrawals → after Refresh the alert count −1 | ☐ |
| AD1-193 | `[built]` Broadcast reaches the apps | AD1-112 → open notifications in the Flutter client app and provider app | The notification is listed with the sender = your staff name | ☐ |
| AD1-194 | `[built]` Profile name flows | Change your name (AD1-132) → send a broadcast | Top bar, Home welcome and the notification's sender in the apps show the new name | ☐ |
| AD1-195 | `[built]` Deleted client still counted on Home (S-053) | Note Home Partners "Clients total" → delete client29 in Clients → Refresh Home | Clients list total −1 but Home Clients total unchanged (statistics count deleted accounts, Laravel parity) — record | ☐ |
| AD1-196 | `[built]` Role change hits an open session | Signed in as a manager with role Accountant (private window) → as superadmin change that manager's role to Admin → in the private window open Coupons | Coupons opens without signing in again (rights are checked on every request) | ☐ |

## N. Gaps / partials vs. the spec (record, don't pass)

| # | Test name | Steps (what you do) | Expected vs. actual | Result |
|---|---|---|---|---|
| AD1-200 | `[gap]` Menu/buttons hidden by role | Sign in as accountant; look for menu filtering | **Intended (FE-1):** after sign-in the app loads `get_my_permissions` / `admin_side_bar` and hides what the role cannot use. **Actual (F300):** never called; everything shown | ☐ |
| AD1-201 | `[gap]` Legacy auth pages | Open `/auth/register`, `/auth/forget-password`, `/auth/verify`, `/auth/details` | URL-only leftovers of a provider sign-up flow; they call endpoints that do not exist under `/api/dashboard`. Not part of the admin product — exclude; record that they are reachable | ☐ |

## Known limitations found while testing (report, don't pass)

- **F300** — (Missing feature, FE, High) The shell never asks the API which permissions the user has: `get_my_permissions`, `get_my_control_permissions` and `admin_side_bar` are not called; the roles store (`setRolesSettings`) is never filled, so every `checkPermission/canVisit` check returns "allowed". Every menu item, "+" add link, quick-dock action, search group and add/edit/delete button is shown to every role; refusals appear only as the Access-denied page after the click (refused saves on a dirty form first trigger the browser's "unsaved changes" prompt). Even if fed, the FE's keys do not match the API's (`clients`≠`client`, `admins`≠`managers`, `roles`≠`role`, `sizes`≠`size`, `cancel_reasons`≠`reject_reason`, `order`≠`orders`…). AD1-071, AD1-079, AD1-126, AD1-183, AD1-200.
- **F301** — (Bug, FE, High) Home asks for products (alerts, charts) regardless of role; a role without `products.index` (accountant, custom roles) is thrown to the Access-denied page right after sign-in and "Back to home" loops. AD1-052.
- **F302** — (Bug, FE, Medium) Global search queries every group; a 403 on any group navigates away to Access denied while typing. AD1-071.
- **F304** — (Bug, FE, Medium) Profile > Account loads the dashboard countries list (needs `countries.index`), so accountant cannot open their own profile. AD1-143.
- **F305** — (Bug, both, Medium) A deactivated/banned staff member with an open session gets 403 on everything including Logout; the app only signs out on 401, so the user is stuck on Access denied. AD1-025.
- **F308** — (Design-convention, BE, Low) Raw translation keys / Arabic text in English UI (Laravel parity): `dashboard.incorrect_password`, "Profile data", `app/driver.auth.personal_info_added_successfully`, send-notification message in English, etc. AD1-132, AD1-139, AD1-142.
- **F310** — (Design-convention, BE, Medium) Profile save requires an e-mail matching `@letters.com` (Laravel rule); seeded `@ewan.test` staff cannot save their profile unchanged. AD1-131.
- **F311** — (Bug, BE, Low) Staff notification show/read/delete accept any staff account's notification, not only the caller's. AD1-108.
- **F312** — (Design-convention, both, Medium) The 60-requests/minute limit is answered as 403, so users see "Access denied" instead of the "Too many requests" page and the charts' 429 retry never runs. AD1-053.
- **F313** — (Design-convention, FE, Low) Error-page URLs are swapped: `/402` shows the 403 page, `/403` shows the 429 page. AD1-160.
- **F314** — (Missing feature, FE, Low) `/profile/provider` is a dead URL-only page (calls endpoints that do not exist). AD1-144.
- **F316** — (Design-convention, FE, Low) "Selected users" can only target clients. AD1-116.
- **F318** — (Design-convention, both, Low) Orders in status "exit from the store" are counted nowhere on Home. AD1-037.

## Traceability

| Feature / endpoint (METHOD path) | Story | Case IDs | Status |
|---|---|---|---|
| POST /api/dashboard/login | S-030 | AD1-001..015, AD1-026, AD1-027 | COVERED |
| POST /api/dashboard/logout | S-030 | AD1-020..022, AD1-025 | PARTIAL (F305) |
| GET /api/dashboard/profile | S-030 | AD1-030, AD1-130 | COVERED |
| POST /api/dashboard/update_profile | S-030 | AD1-131..137 | PARTIAL (F310) |
| POST /api/dashboard/change_password | S-030 | AD1-138..142, AD1-182 | PARTIAL (F308) |
| GET /api/dashboard/statistics | S-053 | AD1-030..042, AD1-050..052 | PARTIAL (F301, F318) |
| GET /api/dashboard/notifications (`type`, `page`) | S-052 | AD1-090..093, AD1-101..105 | COVERED |
| GET /api/dashboard/unread-notification-count | S-052 | AD1-090, AD1-091 | COVERED |
| GET /api/dashboard/notifications/{id} (marks read) | S-052 | AD1-094, AD1-106..108 | PARTIAL (F311) |
| POST /api/dashboard/{id}/read_notification | S-052 | AD1-103 | COVERED |
| DELETE /api/dashboard/notifications/{id} | S-052 | AD1-097, AD1-109, AD1-110 | COVERED |
| POST /api/dashboard/notifications (broadcast) | S-052 | AD1-111..126 | PARTIAL (F300, F316) |
| GET /api/dashboard/clients_without_pagination (send form picker) | S-033 | AD1-115..117 | COVERED |
| GET /api/dashboard/countries (profile phone code) | S-016 | AD1-130, AD1-143 | PARTIAL (F304) |
| GET /api/dashboard/orders?status=pending / orders (alerts, charts, search) | S-046 | AD1-043..045, AD1-061, AD1-062 | COVERED |
| GET /api/dashboard/orders/{id} (search by number) | S-046 | AD1-062 | COVERED |
| GET /api/v2/dashboard/products (alerts `needs_verification`, search `keyword`) | S-037 | AD1-043, AD1-063 | PARTIAL (F301, F302) |
| GET /api/dashboard/products?keyword= (chart pictures) | S-036 | AD1-044 | COVERED |
| GET /api/dashboard/withdrawals?status=pending (alerts) | S-050 | AD1-043, AD1-192 | COVERED |
| GET /api/dashboard/category?keyword= (search) | S-022 | AD1-064, AD1-067 | COVERED |
| GET /api/dashboard/client?keyword= (search) | S-033 | AD1-065 | COVERED |
| GET /api/dashboard/provider?keyword= (search) | S-033 | AD1-066 | COVERED |
| GET /api/dashboard/admin_side_bar | S-030 / R-03 | AD1-200 (see AD2-131) | GAP (no live UI) |
| GET /api/dashboard/get_my_permissions | S-030 / R-03 | AD1-200 (see AD2-130) | GAP (no live UI) |
| GET /api/dashboard/get_my_control_permissions | S-030 / R-03 | AD1-200 (see AD2-130) | GAP (no live UI) |
| Rate limiter (60 / min, refusal rendered as 403) | S-010 | AD1-053 | PARTIAL (F312) |
| Dashboard permission gate (403 → Access-denied page) | R-03 | AD1-051, AD1-052, AD1-160, AD1-183 | PARTIAL (F300) |
| Deleted-account token → 401 | R-04 / FE-2 | AD1-024 | COVERED |
| GET /test | S-054 | AD1-170 | COVERED (API fallback) |
| GET / , GET\|POST /dashboard/login, GET /activate/{code}, POST /setPassword, GET /password/reset, POST /password/email, GET /password/reset/{token}, POST /password/reset, POST /logout, GET\|POST /broadcasting/auth | S-054 | AD1-171..175 | GAP (no UI; API fallback) |
| GET /api/dashboard/provider_data, GET /api/dashboard/categories (`/profile/provider`) | — | AD1-144 | GAP (missing in .NET; dead screen) |
| Saved views (browser-only, no endpoint) | — | AD1-080..085 | COVERED |
| Quick-actions dock (browser-only) | — | AD1-075..079 | PARTIAL (F300) |
