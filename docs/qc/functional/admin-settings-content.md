# Functional Tests — Admin Dashboard: Settings hub, Web settings & Content pages

## Story objective (what we're verifying)

The **Settings hub** (`/scope-settings`) is the dashboard's entry point to platform configuration: **General settings**
(commission %, provider wallet minimum, wallet top-up maximum, return window and return-policy text, contact phone /
WhatsApp / address / map location, social links) and the three **content pages** the apps show — **About us**,
**Terms and conditions**, **Privacy policy** — each made of ordered bilingual sections (title, text, optional slug,
ordering; About also has a per-language image). It also links to the geography screens (Countries / Cities / Districts,
tested in `admin-reference-data.md`, prefix AD3).

The settings form only offers the keys the API accepts. Values the system reads but the API cannot change (VAT %,
"shipping calculated by", shipping price per km, SMS service, project name…) are shown **read-only** at the bottom.

**Screens / routes** (Vue admin, branch `feature/ui-unified-shell`):

| Screen | Menu path | Route |
|---|---|---|
| Settings hub | Sidebar group Settings > Settings | `/scope-settings` |
| General (web) settings | Hub card "General settings" | `/scope-settings/settings` |
| About us sections / add / edit | Hub card "About us" | `/scope-settings/about`, `/scope-settings/about/form`, `/scope-settings/about/form/:id` |
| Terms sections / add / edit | Hub card "Terms and conditions" | `/scope-settings/terms`, `.../terms/form`, `.../terms/form/:id` |
| Privacy sections / add / edit | Hub card "Privacy policy" | `/scope-settings/privacy`, `.../privacy/form`, `.../privacy/form/:id` |

**Stories covered:** S-019 content pages, S-020 settings & help pages (and the app-side help endpoints). Handoffs: FE-1, FE-6 (201 on content create).

**Tester notes**
- Sign in at `/auth/login` as `superadmin@ewan.test`, `admin@ewan.test` or `accountant@ewan.test` with the demo password (see README).
- Seed data: About sections "about 1" (ordering 1), "about 2" (2); Terms "terms 1" (3), "terms 2" (4); Privacy "privacy 1" (5), "privacy 2" (6) — English text "Simulation text.", Arabic "نص تجريبي للمحاكاة.". Settings seeded: VAT 15, app percentage 10, shipping on = city, currency SAR, min provider wallet 0. **No** return-days, contact or social values are seeded, so the settings form opens with those empty.
- Content ordering numbers are unique **within one page** (About, Terms or Privacy) — use high unique numbers per run (e.g. 9xx).
- Saving General settings writes every key at once; note the original values first and restore them after the run.

> Run every row **through the UI**. Tags: `[built]` testable now · `[partial]` works but not as intended (note actual behaviour) · `[gap]` not built (case written for when it is).
> Mark each row ✅/❌ in Result.

## A. Settings hub

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD4-001 | `[built]` Hub opens with three groups | As superadmin click Settings in the sidebar | Header "Settings"; groups **Platform** (General settings), **Content** (About us, Terms and conditions, Privacy policy), **Geography** (Countries, Cities, Districts); each card has icon, title and hint | ☐ |
| AD4-002 | `[built]` Each card opens the right screen | Click every card in turn, using the breadcrumb "Settings" to return | General → `/scope-settings/settings`; About → `/scope-settings/about`; Terms → `.../terms`; Privacy → `.../privacy`; Countries → `.../countries/all`; Cities → `.../cities/all`; Districts → `.../districts/all` (cities and districts cards are no longer swapped) | ☐ |
| AD4-003 | `[built]` Hub is hidden once inside a child | Open About us | Only the About list shows (the card grid is not repeated above it); breadcrumb Home > Settings > About us | ☐ |
| AD4-004 | `[built]` Keyboard navigation | Tab through the cards, press Enter on "Privacy policy" | Visible focus ring on each card; Enter opens Privacy | ☐ |

## B. Content pages — list (About / Terms / Privacy) (S-019)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD4-010 | `[built]` About list shows sections by order | Open About us | Header "About us" + **Add section**; hint "Sections appear in the apps by their order number."; count "2 sections"; cards "about 1" (badge 1) then "about 2" (badge 2) with plain-text excerpt "Simulation text.", creation date, image thumbnail when the file exists, edit and delete icons | ☐ |
| AD4-011 | `[built]` Terms and Privacy lists | Open Terms, then Privacy | Terms: "terms 1" (3), "terms 2" (4); Privacy: "privacy 1" (5), "privacy 2" (6). No About section appears in Terms/Privacy and vice-versa | ☐ |
| AD4-012 | `[built]` Empty state | Precondition: delete every Privacy section (restore later). Open Privacy | Empty state "No sections yet" with the page's description and an **Add section** button | ☐ |
| AD4-013 | `[built]` HTML text shown as plain excerpt | Create a Terms section whose text has bold, a list and `&nbsp;` | Card excerpt shows plain words (no tags, no `&nbsp;`), clamped to 2 lines; a section with no text shows "no text" | ☐ |
| AD4-014 | `[partial]` Pagination and ordering across pages | Precondition: 16+ Terms sections with mixed ordering. Open Terms, then page 2 | 15 per page. **Actual (F418):** the API pages newest-first and the screen sorts only the current page by ordering, so the order shown across pages differs from the app order | ☐ |
| AD4-015 | `[built]` Load error | Stop the API → open About | Error card with Retry | ☐ |

## C. Content pages — add / edit / validation (S-019, FE-6)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD4-020 | `[built]` Add a Terms section (201) | Terms > Add section → Title AR `شروط الاختبار`, Title EN `QA Terms`, Slug AR `qa-terms-ar`, Slug EN `qa-terms`, Ordering `901`, Text AR `نص اختبار`, Text EN `QA text` → Save | Toast "added successfully"; back on Terms the new card sits at position by badge 901 (last) | ☐ |
| AD4-021 | `[built]` Add an About section with images | About > Add section → titles `من نحن QA`/`QA About`, texts, ordering `902`, Image AR = JPG, Image EN = PNG → Save | Saved; card shows the image of the current language; switch language → the other language's image | ☐ |
| AD4-022 | `[built]` Images only on About | Open Terms > Add and Privacy > Add | No image section (only titles, slugs, ordering, text) | ☐ |
| AD4-023 | `[built]` Required titles and texts | Empty form → Save; then fill titles only → Save; then type only spaces / an empty bold tag in the text editor | Errors "Title (Arabic/English) is required" and "Text (Arabic/English) is required"; whitespace or empty formatting still counts as empty | ☐ |
| AD4-024 | `[built]` Title max 250 | Title EN of 250 chars, then 251 | 250 accepted; 251 shows the title-length error | ☐ |
| AD4-025 | `[built]` Ordering must be a whole number ≥ 1 | Ordering `0`, `-3`, `2.5`, `abc` | Inline "order must be a whole number of 1 or more"; empty ordering allowed | ☐ |
| AD4-026 | `[built]` Duplicate ordering refused within the page | Terms > Add with ordering `3` (terms 1 uses it) | Error toast (ordering already taken); no new section | ☐ |
| AD4-027 | `[built]` Same ordering allowed on another page | Privacy > Add with ordering `901` (used by QA Terms) | Saved — uniqueness is per page | ☐ |
| AD4-028 | `[built]` Image type and size | About > Add with a GIF as Image AR; then a 25 MB JPG | GIF: image-type error; 25 MB: toast "larger than 20 MB", not attached | ☐ |
| AD4-029 | `[built]` Edit round-trip | Edit QA Terms → change both titles, slugs, ordering 903, both texts → Save → reopen | All fields persisted; the edit form loaded the stored rich text | ☐ |
| AD4-030 | `[built]` Clearing slugs on edit | Edit QA Terms → empty both slugs → Save → reopen | Slugs empty; the card no longer shows the slug chip | ☐ |
| AD4-031 | `[built]` Replace one About image only | Edit QA About → pick a new Image EN only → Save | EN image replaced; AR image unchanged | ☐ |
| AD4-032 | `[built]` Edit a section of another page via URL | Open `/scope-settings/terms/form/<QA About id>` | Error state "couldn't load" (a block is never reachable through another page's URL, S-019 US2) | ☐ |
| AD4-033 | `[built]` Unsaved guard and double submit | Edit QA Terms, type, click Cancel; then double-click Save on a valid form | Confirm "You have unsaved changes…"; Save sends once ("Saving…") | ☐ |

## D. Content pages — delete

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD4-040 | `[built]` Delete a section | Terms > delete QA Terms → confirm | Confirm dialog; toast "deleted successfully"; card removed, count −1 | ☐ |
| AD4-041 | `[built]` Cancel delete | Delete icon on "about 1" → Cancel | Nothing removed | ☐ |
| AD4-042 | `[built]` Deleted section leaves the app | After AD4-040 open the client app Terms page | QA Terms no longer shown | ☐ |

## E. General settings — load and fields (S-020)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD4-050 | `[built]` Form loads stored values | Hub > General settings | Sections: 1 Commission & wallet (App percentage * = 10, Min provider wallet * = 0, Max charge), 2 Returns (Return days *, Return policy AR / EN), 3 Contact & location (Phone, WhatsApp, Address, map, "Location not set" text), 4 Social links (Facebook, Twitter, Instagram, YouTube, Snapchat, TikTok, Pinterest); then a read-only panel | ☐ |
| AD4-051 | `[built]` Read-only values panel | Look at the bottom panel | Shows VAT "15%", Shipping calculated by "City", and any other stored read-only value (shipping price, SMS service, project name); none are editable | ☐ |
| AD4-052 | `[built]` Map picks the location | Click on the map near Riyadh | Marker moves; text turns green "Location set" with the lat, lng (left-to-right) | ☐ |
| AD4-053 | `[built]` Phone / social inputs are left-to-right | Type in Phone and Facebook in Arabic UI | Text aligned left, typed left-to-right | ☐ |
| AD4-054 | `[built]` Load error | Stop the API → open General settings | Error card "couldn't load settings" with Retry | ☐ |

## F. General settings — validation

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD4-060 | `[built]` Required keys | Clear App percentage, Return days and Min provider wallet → Save | Three inline "… is required" errors; nothing sent | ☐ |
| AD4-061 | `[built]` App percentage bounds | Values `-1`, `0`, `100`, `101`, `12.5`, `abc` | −1: "can't be negative"; 101: "max 100"; 12.5: "whole number"; abc: "must be a number"; 0 and 100 accepted | ☐ |
| AD4-062 | `[built]` Return days | `-1`, `0`, `7`, `2.5` | −1 and 2.5 refused inline; 0 and 7 accepted | ☐ |
| AD4-063 | `[partial]` Min provider wallet above 0 refused (F406) | Min provider wallet `100` | Warning under the field "The server currently refuses any value above 0…"; Save → error toast (must not be greater than 0); `0` and `-50` save | ☐ |
| AD4-064 | `[built]` Max charge | `-1`, empty, `5000` | −1: "can't be negative"; empty and 5000 accepted | ☐ |
| AD4-065 | `[built]` Text lengths | Phone, WhatsApp and Address of 250 chars, then 251 | 250 accepted; 251 shows "max 250" error | ☐ |
| AD4-066 | `[built]` Return policy length | Return policy EN `ab` (2 chars), then `abc`, then empty | 2 chars: "3 to 100000 characters"; `abc` and empty accepted | ☐ |
| AD4-067 | `[built]` Social links must be URLs | Facebook `facebook.com/ewan` (no scheme), then `https://facebook.com/ewan`, then empty | No scheme: "enter a valid URL"; full URL and empty accepted. Same for all 7 social fields | ☐ |

## G. General settings — save

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD4-070 | `[partial]` Save all fields | Fill App % `12`, Return days `7`, Min wallet `0`, Max charge `5000`, Return policy AR/EN `سياسة QA`/`QA policy`, Phone `+966510000099`, WhatsApp `+966510000098`, Address `QA Street, Riyadh`, map point, Facebook `https://facebook.com/ewanqa`, Instagram `https://instagram.com/ewanqa` → Save | Success toast, back on the hub; reopening shows every value and "Location set". **Actual toast text (F404):** raw key `app/driver.auth.personal_info_added_successfully` | ☐ |
| AD4-071 | `[built]` Clearing optional values | Clear Max charge, WhatsApp and Instagram → Save → reopen | Those fields empty; required fields unchanged | ☐ |
| AD4-072 | `[built]` Location kept when not touched | Reopen and Save without touching the map | Stored lat/lng unchanged | ☐ |
| AD4-073 | `[built]` Unsaved guard | Edit App %, click Cancel | Confirm "You have unsaved changes…"; OK returns to the hub without saving | ☐ |
| AD4-074 | `[gap]` Edit VAT / shipping mode / shipping price | Look for VAT %, "shipping calculated by", shipping price per km, contact e-mail, app-store links in the form | **Intended:** editable platform settings. **Actual (F407):** not editable anywhere (VAT and shipping only read-only; e-mail and store links absent) | ☐ |

## H. Permissions / roles (FE-1)

> Superadmin and **admin** hold `settings.*`, `about.*`, `terms.*`, `privacy.*`, `countries/cities/districts.*`.
> **Accountant** holds none. The dashboard never loads permissions (F400), so the hub and its cards are visible to the
> accountant; the API refusal (403) sends the browser to `/402`: lock icon, "You don't have access to this page" /
> "This page isn't available for your account. If you need it, ask a system admin for access.", buttons Home (and Back).

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD4-080 | `[built]` Superadmin | Run AD4-020, AD4-029, AD4-040, AD4-070 as superadmin | All succeed | ☐ |
| AD4-081 | `[built]` Admin | Sign in as `admin@ewan.test`; add, edit and delete an About section; change Return days and Save General settings | All succeed | ☐ |
| AD4-082 | `[partial]` Accountant sees the hub | Sign in as `accountant@ewan.test` → Settings | **Intended:** Settings hidden. **Actual (F400):** hub opens with all 7 cards (the hub itself loads no data) | ☐ |
| AD4-083 | `[built]` Accountant refused on General settings | Accountant → General settings card | Access-denied page (URL `/402`); no values shown | ☐ |
| AD4-084 | `[built]` Accountant refused on content lists and edit forms | Accountant → About us card; then open `/scope-settings/terms/form/<terms 1 id>` | Both land on the access-denied page | ☐ |
| AD4-085 | `[partial]` Accountant add form | Accountant → open `/scope-settings/privacy/form`, fill title/text, Save | **Actual (F400):** empty form opens; Save is refused → unsaved-changes confirm → access-denied page; nothing created (check as admin) | ☐ |

## I. Language / RTL

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD4-090 | `[built]` Arabic hub and forms | Switch to Arabic; open the hub, General settings, About | RTL layout; card chevrons point left; labels, hints and inline errors in Arabic; numbers and URLs stay left-to-right | ☐ |
| AD4-091 | `[built]` Content list follows the language | In Arabic open About | Titles/excerpts of the Arabic version ("نص تجريبي للمحاكاة.") and the Arabic image; English UI shows the English version | ☐ |
| AD4-092 | `[built]` Server toasts follow the language | Add a Privacy section in Arabic, then one in English | "تمت الإضافة بنجاح" then "added successfully" | ☐ |
| AD4-093 | `[built]` Rich-text editor direction | In Arabic type in Text AR and Text EN | Arabic editor right-to-left; text saved and shown correctly | ☐ |

## J. Integration with other screens

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD4-100 | `[built]` About sections in the client app | After AD4-021 open the Flutter client app > Profile > About us (English, then Arabic) | Sections in ordering order, QA About last; title, HTML text and the language's image | ☐ |
| AD4-101 | `[built]` Terms in the client app | After AD4-020 open the app > Terms and conditions | QA Terms shown in its ordering position | ☐ |
| AD4-102 | `[partial]` Privacy page label in the app | Add Privacy section `QA Privacy` → app Profile menu | Privacy sections appear under the menu item labelled **"Return policy"** (the app has no "Privacy" item, F419) | ☐ |
| AD4-103 | `[built]` Return-policy text on product pages | Set Return policy EN `QA policy` / AR `سياسة QA` (AD4-070) → app product details > Return policy | The sheet shows the text of the app language | ☐ |
| AD4-104 | `[built]` Contact Us map and social icons | After AD4-070 open the app > Contact us | Map pin at the saved location; Facebook and Instagram icons that open the saved URLs (only links starting with http are shown) | ☐ |
| AD4-105 | `[partial]` Contact info not displayed in the app | Look for the saved phone, WhatsApp and address on the app Contact us screen | **Actual (F420):** the app reads them but shows only the map, social icons and the message form; Snapchat/TikTok links are ignored | ☐ |
| AD4-106 | `[built]` VAT drives the cart | client1 adds a product (e.g. 100 SAR) to the cart | Cart invoice shows VAT 15% (15 SAR); the value equals the read-only VAT in AD4-051 | ☐ |
| AD4-107 | `[built]` Max charge drives wallet top-up | Set Max charge `500` → client1 wallet > Charge `600` | Refused with "Maximun charge value is 500" (sic); `500` accepted (clear the value afterwards: empty means the system default of 10,000) | ☐ |
| AD4-108 | `[built]` Return window drives return requests | Set Return days `0` → client1 requests a return on a delivered/finished order | Refused "you skipped the allowed days for return"; with `30` the request is accepted (restore) | ☐ |
| AD4-109 | `[built]` App percentage on new orders | Set App % `12` → client1 places a new order → open it in admin Orders details | The platform commission of the new order is computed with 12% (older orders keep their percentage) | ☐ |
| AD4-110 | `[built]` Contact message from the app | App Contact us → name, phone, e-mail, message → Send | Success message "Send successfully"; empty fields refused with validation messages | ☐ |

## Gaps / partials (record, don't pass)

| # | Test name | Steps (what you do) | Expected vs. actual | Result |
|---|---|---|---|---|
| AD4-120 | `[gap]` Contact messages inbox | Look for a dashboard screen listing messages sent from app Contact us | **Intended:** staff can read contact messages. **Actual:** no dashboard screen (record; not part of S-020 dashboard routes) | ☐ |
| AD4-121 | `[gap]` Settings list paging | (API-level) `GET /api/dashboard/settings?page=2` | **BE:** 25 rows per page; the form reads page 1 only — once more than 25 keys exist, older keys would not load into the form | ☐ |

## Known limitations found while testing (report, don't pass)

- **F400** — Medium · Bug · FE — permissions are never loaded, so the hub, cards and Add/Edit/Delete buttons show to the accountant; refusal only after a click (see AD3). AD4-082, AD4-085.
- **F404** — Low · Bug · BE — General settings save toast shows the raw key `app/driver.auth.personal_info_added_successfully` (missing translation, Laravel parity). AD4-070.
- **F406** — Medium · Bug · BE — `min_provider_wallet` rule is `max:0`, so any positive minimum is refused (the form warns but cannot save). AD4-063.
- **F407** — Medium · Missing feature (gap) · both — VAT %, shipping mode, shipping price per km, contact e-mail and app-store links cannot be changed from the dashboard (VAT and shipping read-only; e-mail and links absent), though the cart and the app's contact data use them. AD4-074.
- **F418** — Low · Design-convention · FE — content lists sort by ordering only within the current page while the API pages newest-first; with more than 15 sections the dashboard order differs from the app order. AD4-014.
- **F419** — Low · Bug · FE (Flutter) — the client app shows the Privacy sections under a menu item labelled "Return policy" and has no Privacy item. AD4-102.
- **F420** — Low · Missing feature (gap) · FE (Flutter) — the app Contact us screen ignores the saved phone, WhatsApp and address and the Snapchat/TikTok links. AD4-105.

## Traceability

| Feature / endpoint (METHOD path) | Story | Case IDs | Status |
|---|---|---|---|
| Settings hub (no API call) | S-020 | AD4-001…004, 082 | COVERED |
| GET /api/dashboard/about | S-019 | AD4-010, 014, 015 | COVERED (F418) |
| POST /api/dashboard/about (201) | S-019 / FE-6 | AD4-021, 023…028 | COVERED |
| GET /api/dashboard/about/{about} | S-019 | AD4-031, 032 | COVERED |
| PUT/PATCH /api/dashboard/about/{about} | S-019 | AD4-031 | COVERED |
| DELETE /api/dashboard/about/{about} | S-019 | AD4-041, 081 | COVERED |
| GET /api/dashboard/terms | S-019 | AD4-011, 013, 014 | COVERED |
| POST /api/dashboard/terms (201) | S-019 / FE-6 | AD4-020, 026 | COVERED |
| GET /api/dashboard/terms/{term} | S-019 | AD4-029, 032 | COVERED |
| PUT/PATCH /api/dashboard/terms/{term} | S-019 | AD4-029, 030 | COVERED |
| DELETE /api/dashboard/terms/{term} | S-019 | AD4-040, 042 | COVERED |
| GET /api/dashboard/privacy | S-019 | AD4-011, 012 | COVERED |
| POST /api/dashboard/privacy (201) | S-019 / FE-6 | AD4-027, 092 | COVERED |
| GET /api/dashboard/privacy/{privacy} | S-019 | AD4-084 | COVERED |
| PUT/PATCH /api/dashboard/privacy/{privacy} | S-019 | AD4-033 (pattern), 029 | COVERED |
| DELETE /api/dashboard/privacy/{privacy} | S-019 | AD4-012 | COVERED |
| GET /api/dashboard/settings | S-020 | AD4-050…054, 121 | COVERED |
| POST /api/dashboard/settings | S-020 | AD4-060…073 | PARTIAL (F404, F406) |
| Non-editable settings (vat_percentage, shipping_on, shipping_price, email, ios_link, android_link) | S-020 | AD4-051, 074 | GAP (F407) |
| GET /api/client/about, GET /api/provider/about | S-020 | AD4-100 | COVERED (provider web has no About page) |
| GET /api/client/terms, GET /api/provider/terms | S-020 | AD4-101, 042 | COVERED |
| GET /api/client/policy, GET /api/provider/policy | S-020 | AD4-102 | PARTIAL (F419) |
| GET /api/client/contact, GET /api/provider/contact | S-020 | AD4-104, 105 | PARTIAL (F420) |
| POST /api/client/contact, POST /api/provider/contact | S-020 | AD4-110 | COVERED |
| GET /api/client/return_policy | S-020 | AD4-103 | COVERED (app reads it through the product details) |
| Setting effects: vat_percentage (cart), max_charge (wallet), allowed_days_for_return (returns), app_percentage (checkout), min_provider_wallet (checkout) | S-020 / S-041 / S-043 / S-047 / S-049 | AD4-106…109, 063 | COVERED |
| Permissions settings.* / about.* / terms.* / privacy.* | FE-1 | AD4-080…085 | PARTIAL (F400) |
| File upload via /api/general/attachments | — | (not used: About images are sent inside the section save) | N/A |
