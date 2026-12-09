# Functional Tests — Admin Dashboard: Access Control (Roles, Permissions, Permission labels & categories, Admins)

## Story objective (what we're verifying)

The **Access** group of the Vue admin side bar is where the superadmin decides who can do what in the dashboard:
**Admins** (staff accounts: name, e-mail, phone, gender, avatar, role, active switch, password), **Roles** (a bilingual
name + a set of permissions picked from a grouped matrix), the **Permissions** catalog (each permission = bilingual title
+ route key + icon + "show in side bar" + "control permission" flags, inside a category), **Permission categories**
(bilingual name, main section, type, icon) and **Main permission sections** (= permission labels: bilingual name, key,
icon). Since the .NET rewrite these rights are **enforced by the API** (R-03, FE-1): each dashboard endpoint needs a key
`{resource}.{action}` (e.g. `countries.index`), the seeded roles are **superadmin** (everything), **admin** (everything
except this Access group) and **accountant** (orders/returns/ratings/clients/providers/wallets read-only + withdrawal
decisions). All Access screens are therefore **superadmin-only**. Deleting a label or category that still has children
is now **refused** (FE-9) and a role can never be deleted (Laravel parity).

**Screens / routes** (Vue admin, branch `feature/ui-unified-shell`):

| Screen | Menu path | Route |
|---|---|---|
| Admins list / add / edit | Access > Admins (+ "+" add link) | `/admins`, `/admins/form`, `/admins/form/:id` |
| Roles list / add / edit | Access > Roles (+ "+") | `/roles`, `/roles/form`, `/roles/form/:id` |
| Permissions list / add / edit | Access > Permissions (+ "+") | `/permissions`, `/permissions/form`, `/permissions/form/:id` |
| Permission categories list / add / edit | Access > Permission Categories (+ "+") | `/permission-categories`, `.../form`, `.../form/:id` |
| Main sections (permission labels) list / add / edit | Access > Permission Labels (+ "+") | `/permission-labels`, `.../form`, `.../form/:id` |

**Stories covered:** S-030 staff managers (+ menu endpoints), S-031 roles & permissions, S-032 permission labels &
categories, R-03 roles & permissions enforcement. Handoffs: FE-1, FE-2, FE-9. Contract note AN-9 (old list toggle).

**Tester notes**
- Sign in at `/auth/login` as `superadmin@ewan.test` (demo password, see README) unless a row says otherwise.
- Seeded catalogue (R-03): 6 main sections — **Settings, Catalogue, Users, Orders, Finance, Access**; 30 permission
  categories, one per resource (e.g. Countries, Cities, … Wallets, Withdrawals, Roles, Permissions, Managers); each
  category holds its permissions titled "View / Details of / Add / Edit / Delete <resource>" with route key = the API key
  (e.g. `countries.index`). Every seeded section and category is **in use** (has children).
- Seeded roles shown in Roles: **Admin** and **Accountant** (the Superadmin role is hidden and cannot be assigned).
  Seeded managers in Admins: `admin@ewan.test` and `accountant@ewan.test` (the superadmin account is not listed).
- Lists use the shared data table (checkbox column + bulk "Delete (n)" bar, phone card layout below 768 px); forms have
  a "* = required" hint, numbered sections, sticky Cancel / Save and an unsaved-changes guard.
- A refused delete shows a small failure dialog with the server message for about 2 seconds; the row stays.
- Several server messages are raw keys (e.g. `dashboard/admin.role.created`) — Laravel parity (F308); record exact text.
- Test data created here (reuse in other files): role **QA Countries viewer** / **عارض الدول**; managers
  `qa.manager1@ewan.com` (phone 966 510009001), `qa.temp@ewan.com` (510009002), `qa.temp2@ewan.com` (510009003),
  `qa.viewer@ewan.com` (510009004), `qa.self@ewan.com` (510009005); main section **QA Section**; category **QA Category**.

> Run every row **through the UI**. Tags: `[built]` testable now · `[partial]` works but not as intended (note actual
> behaviour + finding) · `[gap]` not built / no UI (case written for when it is, or API fallback).
> Mark each row ✅/❌ in Result.

## A. Roles

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD2-001 | `[built]` Roles list | Access > Roles | Title "Roles", count "N roles", rows **Admin** and **Accountant** (no Superadmin), each with #id, a "N permissions" chip and the first 3 permission titles + "+N"; row actions edit / delete | ☐ |
| AD2-002 | `[partial]` Out-of-date notice | Read the info box above the table | **Actual (F306):** it says permissions are not applied "neither on the server nor in the dashboard" — no longer true (the API enforces them). Record | ☐ |
| AD2-003 | `[built]` Add-role form | **Add role** | Step "Role name" (Name in Arabic *, Name in English *); step "Permissions": one card per permission category (with its main section caption), checkbox per permission, per-card select-all, a search box, "x of y selected", **Select all** / **Clear all** | ☐ |
| AD2-004 | `[built]` Create a role | Name AR `عارض الدول`, EN `QA Countries viewer`; search `Countries`; tick only **View Countries** → Save | Success toast (raw key `dashboard/admin.role.created`, F308); back to Roles; new row with "1 permissions" | ☐ |
| AD2-005 | `[built]` Names required | Both names empty, one permission ticked → Save | "Name in Arabic is required", "Name in English is required"; nothing sent | ☐ |
| AD2-006 | `[built]` Name length boundaries | EN name `QA` (2) → Save; `QAx` (3); 250 characters; 251 characters | 2 and 251 → "The name must be 3 to 250 characters"; 3 and 250 accepted | ☐ |
| AD2-007 | `[built]` At least one permission | Valid names, nothing ticked → Save | "Choose at least one permission"; nothing sent | ☐ |
| AD2-008 | `[built]` Matrix helpers | Search `Withdrawals` → only that card; clear search → per-card select-all on **Countries** → **Select all** → **Clear all** | Search filters cards/permissions; card select-all ticks its 5 permissions (count updates); Select all ticks every permission (x = y); Clear all unticks all | ☐ |
| AD2-009 | `[built]` Same name twice | Create another role with the same names as AD2-004 | Saved (there is no unique-name rule) — record; delete it is impossible (AD2-013), so keep it named `QA duplicate` instead if you want a clean list | ☐ |
| AD2-010 | `[built]` Edit a role | Edit **QA Countries viewer** | Names and the ticked permission are prefilled; tick **Add Countries** → Save → toast (raw key `dashboard/admin.role.updated`); list shows "2 permissions". Untick Add Countries again → Save | ☐ |
| AD2-011 | `[built]` Edit — remove all permissions | Edit the role → Clear all → Save | "Choose at least one permission"; nothing changed | ☐ |
| AD2-012 | `[built]` Unsaved-changes guard | Edit a role → change the English name → click Roles in the side bar | Browser confirm "You have unsaved changes…"; Cancel stays; OK leaves without saving | ☐ |
| AD2-013 | `[partial]` Delete an unused role | Delete **QA duplicate** (no admin uses it) → confirm | **Actual (F309):** refused — failure dialog `dashboard/admin.role.has_users` (raw key); the role stays. Laravel never deleted a role either. **Intended:** an unused role can be deleted | ☐ |
| AD2-014 | `[built]` Delete an in-use role | Delete **Accountant** → confirm | Refused with the same message; role and its admins unchanged | ☐ |
| AD2-015 | `[built]` Bulk delete | Tick two roles → bulk "Delete (2)" → confirm | Both refused; list unchanged | ☐ |
| AD2-016 | `[built]` Seeded Admin role content | Edit **Admin** (do not save) | Every permission ticked except the Roles, Permissions, Permission categories, Permission groups and Managers cards | ☐ |
| AD2-017 | `[built]` Superadmin role is hidden | Ask a developer for the superadmin role id (usually 1) → open `/roles/form/<id>` | Error state "Couldn't load the role" (404) — it cannot be edited from the UI | ☐ |
| AD2-018 | `[built]` Unknown role id | Open `/roles/form/999999` | Error state "Couldn't load the role" with Retry | ☐ |

## B. Permissions catalog

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD2-020 | `[built]` Permissions list | Access > Permissions | Permissions grouped under their category (15 categories per page); each row: title (other language below), route, icon, chips "Shown in the sidebar"/"Not in the sidebar" and "Control permission"; edit / delete per row | ☐ |
| AD2-021 | `[built]` Paging | Go to page 2 | The remaining categories (30 seeded → 2 pages); `?page=2` in the address bar | ☐ |
| AD2-022 | `[built]` Add form | **Add permissions** | Step 1 Permission category * (select); step 2 one row: Title AR *, Title EN *, Route * (select from a fixed list), Icon, Show in sidebar (on), Control permission (on); "Add another permission" and per-row Remove | ☐ |
| AD2-023 | `[built]` Category required | Fill a row, no category → Save | "Choose the permission category"; nothing sent | ☐ |
| AD2-024 | `[built]` Row fields required | Category **QA Category** (AD2-051), Titles empty, no route → Save | Title AR/EN required and "Choose the route" errors on the row | ☐ |
| AD2-025 | `[built]` Title boundaries | Title EN `ab` (2), then `abc` (3), 250, 251 characters | 2/251 → "The text must be 3 to 250 characters"; 3/250 accepted | ☐ |
| AD2-026 | `[partial]` Create permissions (2 rows) | Category QA Category; row 1 `عرض تجربة` / `QA view`, route = first entry "عرض كل الاسليدر — sliders/show-all"; **Add another permission**; row 2 `تعديل تجربة` / `QA edit`, another route → Save | Saved (success toast); both appear under QA Category. **Actual (F307):** their route keys are Laravel-era names (e.g. `slider/.GET`), which the .NET API never checks — granting them in a role gives no access (see AD2-122) | ☐ |
| AD2-027 | `[built]` Same route twice in one save | Add 2 rows with the **same** route → Save | Refused: "has already been taken" on the route; nothing saved | ☐ |
| AD2-028 | `[built]` Route already used | Add one row with the route used in AD2-026 row 1 → Save | Refused "has already been taken" | ☐ |
| AD2-029 | `[built]` Remove a row | Add 3 rows → Remove the middle one → Save valid data | Only the 2 remaining rows are saved, titles matching the right routes | ☐ |
| AD2-030 | `[built]` Edit a seeded permission (title only) | Edit **View Countries** | Category shown read-only ("can't be moved"); Route shows "Current route — countries.index"; change EN title to `View Countries QA` → Save → toast; list shows the new title; admin can still open Countries. Restore the title | ☐ |
| AD2-031 | `[partial]` Edit a seeded permission's route (destructive — restore after) | Edit **View Cities** → pick any route from the list → Save → sign in as admin → Settings > Cities | **Actual (F307):** admin now gets the Access-denied page on Cities (the key `cities.index` was replaced by a Laravel-era name). Restore: ask a developer to reset the key to `cities.index` (the UI list cannot pick it back) | ☐ |
| AD2-032 | `[built]` Edit — flags | Edit `QA view` → switch off "Show in sidebar", switch off "Control permission" → Save | Chips update to "Not in the sidebar", no "Control permission" | ☐ |
| AD2-033 | `[built]` Delete a permission held by a role | Add `QA view` to role QA Countries viewer (now 2 permissions) → delete `QA view` → confirm "removed from every role…" | Success; permission gone; Roles shows QA Countries viewer with 1 permission | ☐ |
| AD2-034 | `[built]` Delete the last permission of a category | Delete `QA edit` (last one in QA Category) | QA Category disappears from the Permissions list (only categories with permissions are listed) | ☐ |
| AD2-035 | `[built]` Unknown id | Open `/permissions/form/999999` | Error state with Retry | ☐ |

## C. Main permission sections (permission labels)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD2-040 | `[built]` List | Access > Permission Labels | Title "Main permission sections"; 6 seeded rows (Settings, Catalogue, Users, Orders, Finance, Access) newest first with name (other language under it), key, icon, created date; edit / delete | ☐ |
| AD2-041 | `[built]` Create | **Add main section** → AR `قسم تجربة`, EN `QA Section`, Key `qa_section`, Icon `fa-flask` → Save | Success toast (raw key); back to the list; QA Section at the top | ☐ |
| AD2-042 | `[built]` Names required / boundaries | Names empty → Save; EN `QA` (2) → Save; 3 and 250 characters; 251 | Required errors; 2/251 → "3 to 250 characters"; 3/250 accepted | ☐ |
| AD2-043 | `[built]` Key and icon optional | Create `قسم ب` / `QA Section B` with Key and Icon empty | Saved; list shows key/icon as empty (not the text "null"/"undefined") | ☐ |
| AD2-044 | `[built]` Edit | Edit QA Section B → EN `QA Section B2`, clear nothing → Save | Saved; list updated; its place in the list does not change | ☐ |
| AD2-045 | `[built]` Delete an unused section | Delete **QA Section B2** → confirm | Success toast; row removed | ☐ |
| AD2-046 | `[built]` Delete a section in use refused (FE-9) | Delete **Finance** → confirm | Failure dialog with "لم يتم حفظ البيانات رجاء المحاولة مره أخرى" (Arabic even in English, F308); Finance stays; Permission categories still lists Wallets and Withdrawals; accountant can still open Withdrawals | ☐ |
| AD2-047 | `[built]` Bulk delete mixed | Create `QA Section C` → tick it and **Orders** → bulk Delete | QA Section C deleted; Orders refused and still listed | ☐ |
| AD2-048 | `[gap]` New section placed last in the side bar (FE-9) | No screen shows the server-built side bar. API tool, as a superadmin-made manager whose role has a permission in QA Category: GET `/api/dashboard/admin_side_bar` | QA Section appears **after** the 6 seeded sections | ☐ |

## D. Permission categories

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD2-050 | `[built]` List | Access > Permission Categories | 30 seeded categories, 25 per page (2 pages), newest first; columns name, main section, type, icon, created; seeded rows show their raw key as type (e.g. `countries`) because they are neither "General" nor "Has sub-sections" — record | ☐ |
| AD2-051 | `[built]` Create | **Add permission category** → AR `فئة تجربة`, EN `QA Category`, Main section **QA Section**, Type **General**, Icon `fa-flask` → Save | Success toast; QA Category at the top with main section "QA Section", type "General" | ☐ |
| AD2-052 | `[built]` Required fields | Save the empty form | Name AR/EN required, "Choose the main section", Type required | ☐ |
| AD2-053 | `[built]` Name boundaries | EN `QA` (2), 3, 250, 251 characters | 2/251 refused "3 to 250 characters"; 3/250 accepted | ☐ |
| AD2-054 | `[built]` Main-section options are named | Open the Main section select | Every option shows its name in the current language (no blank options) | ☐ |
| AD2-055 | `[built]` Edit | Edit QA Category → Main section **Settings**, Type **Has sub-sections** → Save | Saved; list shows Settings and "Has sub-sections" | ☐ |
| AD2-056 | `[built]` Delete a category in use refused (FE-9) | Delete **Countries** → confirm | Failure dialog (Arabic "something went wrong" text); Countries stays; its 5 permissions still listed in Permissions; admin still opens Countries | ☐ |
| AD2-057 | `[partial]` Delete-confirm wording | Click delete on any category | **Actual (F306):** the confirmation says "The server doesn't check for permissions inside it" — no longer true (FE-9). Record | ☐ |
| AD2-058 | `[built]` Delete an unused category, then its section | Make sure QA Category has no permissions (AD2-034) → delete QA Category → then delete QA Section | Both deleted (QA Section is unused once its category is gone) | ☐ |
| AD2-059 | `[built]` Delete QA Section while QA Category exists | Recreate QA Section + QA Category → delete QA Section | Refused (FE-9); then delete QA Category, then QA Section → both succeed | ☐ |
| AD2-060 | `[gap]` New category placed last in the side bar | API tool: GET `/api/dashboard/admin_side_bar` as a manager whose role holds a permission in the new category | The new category is listed after the existing ones of its section | ☐ |

## E. Admins (managers)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD2-065 | `[built]` Admins list | Access > Admins | Title "Admins", count; rows: avatar + name + #id, contact (+966 phone as a call link, e-mail as a mail link), role chip, status chip (Active / Inactive / Banned), created date; newest first; seeded admin and accountant listed, superadmin **not** listed | ☐ |
| AD2-066 | `[built]` Search by name | Search `Admin` | Matching managers only; a "Search: Admin" chip with × and Reset; the total count hides while searching | ☐ |
| AD2-067 | `[built]` Search by phone / e-mail | Search `510000003`, then `accountant@` | Accountant found both times | ☐ |
| AD2-068 | `[built]` Clients are not leaked (S-030 decision 3) | Search `client1` | "No admin matches the search." (clients/providers never appear) | ☐ |
| AD2-069 | `[built]` Clear search | Click × on the chip | Full list returns | ☐ |
| AD2-070 | `[built]` Add form | **Add admin** | Step 1 Account: avatar (optional, JPG/PNG), Full name *, Email *, Phone * (code + number), Gender *; step 2 Role * (Admin / Accountant / custom — **no Superadmin**) and Active switch (on); step 3 Password * and Confirm | ☐ |
| AD2-071 | `[built]` Create a manager | Avatar PNG, Full name `QA Manager One`, Email `qa.manager1@ewan.com`, +966 `510009001`, Male, Role Accountant, Active on, Password `QaPass-01` twice → Save | Success toast (raw key `app/driver.auth.personal_info_added_successfully`, F308); row at the top with role Accountant, Active; sign-in with it works | ☐ |
| AD2-072 | `[built]` Required fields | Save the empty form | Errors: name, e-mail, phone code, phone, gender, role, password | ☐ |
| AD2-073 | `[built]` Name boundaries | Full name `Q` (1); `QA` (2); 255 characters; 256 characters | 1 and 256 → "2 to 255 characters"; 2 and 255 accepted | ☐ |
| AD2-074 | `[built]` Invalid / duplicate e-mail | Email `qa.manager` → Save; then `admin@ewan.test` | "Enter a valid email"; then server "The email has already been taken." | ☐ |
| AD2-075 | `[built]` Phone digits for +966 (9) | Phone `51000900` (8), `5100090011` (10), `51a009001`, `0510009006` | 8/10 digits → "must be 9 digits"; letters → digits only; leading 0 + 9 digits accepted (zero dropped) | ☐ |
| AD2-076 | `[partial]` Phone used by another account | Phone `510000002` (the admin's) with a new e-mail → Save | Refused with the raw key `app/driver.auth.not_registered_try_again` (F308) — record the text | ☐ |
| AD2-077 | `[built]` Password rules | Password `12345` (5) + same confirm; then `QaPass-01` / confirm `QaPass-02` | "at least 6 characters"; "Passwords don't match" | ☐ |
| AD2-078 | `[built]` Avatar type | Pick a GIF as avatar → Save | Refused (JPG/PNG only); nothing saved | ☐ |
| AD2-079 | `[built]` Edit keeps the password | Edit `qa.manager1@ewan.com` → change name to `QA Manager 1`, leave password empty → Save | Saved; signing in with `QaPass-01` still works | ☐ |
| AD2-080 | `[built]` Change role | Edit qa.manager1 → Role **Admin** → Save | Role chip "Admin"; if qa.manager1 is signed in elsewhere, its next click to e.g. Coupons works without re-login | ☐ |
| AD2-081 | `[built]` Deactivate (AN-9) | Edit qa.manager1 → switch **Active** off → Save | Status chip "Inactive"; sign-in refused "The account is not activated" (AD1-010). There is **no** toggle in the list (the old `admins/{id}/toggle-active-user` call, AN-9, is gone; activation is only through this form) | ☐ |
| AD2-082 | `[built]` Re-activate | Edit qa.manager1 → Active on → Save | Chip "Active"; can sign in again | ☐ |
| AD2-083 | `[built]` Delete a manager (FE-2) | Delete `qa.temp@ewan.com` → confirm | Success toast; row removed; an open session of that manager is signed out on its next click (AD1-024) | ☐ |
| AD2-084 | `[built]` Bulk delete | Create two throw-away managers → tick both → bulk Delete | Both removed | ☐ |
| AD2-085 | `[built]` Unknown id | Open `/admins/form/999999` | Error state "Couldn't load the admin" with Retry | ☐ |
| AD2-086 | `[built]` Own row protected | Create role `QA Managers` with all **Managers** permissions + **View Roles** + **View Countries**, and manager `qa.self@ewan.com` (510009005) with it → sign in as qa.self → Admins → open its own edit form | Own row has a "You" chip, no delete button, not selectable for bulk delete; in its own edit form the Active switch is disabled with a note | ☐ |

## F. Only superadmin — refusals for admin and accountant

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD2-090 | `[partial]` Admin sees the Access menu | Sign in as admin → side bar | **Actual (F300):** the Access group (Admins, Roles, Permissions, Permission Categories, Permission Labels, each with "+") is shown. **Intended:** hidden for admin | ☐ |
| AD2-091 | `[built]` Admin — Roles refused | As admin click Access > Roles | Access-denied page (403); no role data shown | ☐ |
| AD2-092 | `[built]` Admin — add role refused | As admin open `/roles/form` (side bar "+") | The form shell appears, then the app moves to the Access-denied page (the permission list is refused) | ☐ |
| AD2-093 | `[built]` Admin — Permissions refused | As admin Access > Permissions | Access-denied page | ☐ |
| AD2-094 | `[built]` Admin — Permission categories refused | As admin Access > Permission Categories; then `/permission-categories/form` | Access-denied page both times (the form's main-section list is refused) | ☐ |
| AD2-095 | `[built]` Admin — Permission labels refused | As admin Access > Permission Labels | Access-denied page | ☐ |
| AD2-096 | `[built]` Admin — add a label refused on save | As admin open `/permission-labels/form` (loads nothing) → AR `قسم`, EN `QA Admin try` → Save | Browser "unsaved changes" confirm may appear (accept) → Access-denied page; as superadmin check: no `QA Admin try` section exists | ☐ |
| AD2-097 | `[built]` Admin — Admins refused | As admin Access > Admins; then `/admins/form` | Access-denied page both times (list and role list refused) | ☐ |
| AD2-098 | `[built]` Admin — edit/delete by URL refused | As admin open `/admins/form/<accountant id>` | Access-denied page; nothing changes | ☐ |
| AD2-099 | `[partial]` Accountant sees the Access menu | Sign in as accountant (start at `/withdrawals`) → side bar | **Actual (F300):** Access group visible. **Intended:** hidden | ☐ |
| AD2-100 | `[built]` Accountant — Roles refused | As accountant Access > Roles | Access-denied page | ☐ |
| AD2-101 | `[built]` Accountant — Permissions refused | As accountant Access > Permissions | Access-denied page | ☐ |
| AD2-102 | `[built]` Accountant — Permission categories refused | As accountant Access > Permission Categories | Access-denied page | ☐ |
| AD2-103 | `[built]` Accountant — Permission labels refused | As accountant Access > Permission Labels; then `/permission-labels/form` → fill → Save | Access-denied page; nothing created | ☐ |
| AD2-104 | `[built]` Accountant — Admins refused | As accountant Access > Admins; `/admins/form` | Access-denied page | ☐ |
| AD2-105 | `[built]` Superadmin always allowed | As superadmin repeat AD2-091..104's screens | Every list opens and every action in sections A–E works | ☐ |

## G. Language / RTL

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD2-110 | `[built]` Bilingual names follow the language | Roles, Permission Labels, Permission Categories and the Role form matrix in Arabic, then English | Role, section, category and permission names in the current language (the other language in small text under it on list pages) | ☐ |
| AD2-111 | `[built]` Validation messages translated | AD2-005 and AD2-072 in both languages | Client-side messages translated; server messages follow the app language (some raw keys, F308) | ☐ |
| AD2-112 | `[built]` RTL layout | Arabic: Admins list (phone and e-mail stay left-to-right), Role form cards, phone card layout | Mirrored layout; phone numbers/e-mails readable left-to-right; nothing clipped | ☐ |
| AD2-113 | `[partial]` FE-9 message language | English UI → AD2-046 | **Actual (F308):** the refusal text is Arabic in the English UI. Record | ☐ |

## H. Integration with other screens

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD2-120 | `[built]` Custom role → manager → access | Role QA Countries viewer (AD2-004) → create `qa.viewer@ewan.com` (510009004) with it → sign in as qa.viewer | Exactly what RB-100..109 describe (Countries list works, everything else refused) | ☐ |
| AD2-121 | `[built]` Role edit takes effect at once | qa.viewer signed in (private window) on Countries → superadmin adds **View Cities** to QA Countries viewer → qa.viewer opens Settings > Cities | Cities list opens without signing in again | ☐ |
| AD2-122 | `[partial]` UI-created permission grants nothing | Create a permission in a category with route "عرض كل العملاء — users/show-all" (if not yet used) → add it to QA Countries viewer → qa.viewer opens Clients | **Actual (F307):** still Access denied (the key is `client/.GET`, the API checks `client.index`). **Intended:** a permission created in the UI can grant access | ☐ |
| AD2-123 | `[built]` New category appears in the Role form only with permissions | Create category QA Category (no permissions) → Add role | QA Category card **not** shown; after adding a permission to it (AD2-026) the card appears | ☐ |
| AD2-124 | `[built]` Deactivated manager in other areas | Deactivate qa.manager1 → as superadmin search Admins for it, check the status chip; try its sign-in | "Inactive" chip; sign-in refused (AD1-010); open sessions stuck (AD1-025, F305) | ☐ |
| AD2-125 | `[built]` Deleted manager's e-mail reusable? | After AD2-083 create a new manager with e-mail `qa.temp@ewan.com` | Record: accepted or "already taken" (the old account is soft-deleted) | ☐ |

## I. Gaps / partials vs. the spec (record, don't pass)

| # | Test name | Steps (what you do) | Expected vs. actual | Result |
|---|---|---|---|---|
| AD2-130 | `[gap]` My permissions (no UI) | API tool, accountant token: GET `/api/dashboard/get_my_permissions`, then `/get_my_control_permissions` | List of the accountant's 13 permissions (id, icon, title, url, back_route_name); control list = only `withdrawals.update`. **No screen uses them (F300)** | ☐ |
| AD2-131 | `[gap]` Side bar tree (no UI) | API tool, accountant token: GET `/api/dashboard/admin_side_bar` | Bare array of sections → categories → side-bar permissions (only the "View …" ones): Users (Clients, Providers), Orders (Orders, Returns, Ratings), Finance (Wallets, Withdrawals) | ☐ |
| AD2-132 | `[gap]` Superadmin menu endpoints | API tool, superadmin token: the three calls above | **Actual (F317):** `get_my_permissions` answers 422, `admin_side_bar` answers `[]` (Laravel parity: superadmin had no role). If the FE adopts FE-1's recommendation, the superadmin would see an empty menu unless special-cased | ☐ |
| AD2-133 | `[gap]` Manager activate endpoint (no UI, AN-9) | API tool, superadmin: GET `/api/dashboard/managers/<qa.manager1 id>/active?is_active=0` (no reason); then `?is_active=0&deactivate_reason=test`; then `?is_active=1` | 1st: 422 "deactivate reason required"; 2nd: manager inactive; 3rd: active again. No screen calls it | ☐ |
| AD2-134 | `[gap]` Managers without pagination (no UI) | API tool, superadmin: GET `/api/dashboard/managers_without_pagination` | All managers (no superadmin), newest first. No screen calls it | ☐ |
| AD2-135 | `[gap]` Dashboard users list (no UI) | API tool, superadmin: GET `/api/dashboard/users`; as accountant the same | Superadmin: every client and provider; accountant: 403 (`users.index`). No screen calls it | ☐ |
| AD2-136 | `[gap]` Permissions without pagination (no UI) | API tool, superadmin: GET `/api/dashboard/permission_not_paginated` | All permissions newest first. Only referenced in commented-out FE code | ☐ |
| AD2-137 | `[gap]` Ban a manager | Look for a ban action in Admins | None exists (only Active on/off); banned-staff sign-in (AD1-011) needs DB preparation | ☐ |

## Known limitations found while testing (report, don't pass)

- **F300** — (Missing feature, FE, High) Access screens and their "+" links are shown to admin and accountant; refusal only after the click (Access-denied page). AD2-090, AD2-099, AD2-130.
- **F306** — (Design-convention, FE, Low) Out-of-date texts: the Roles page notice says permissions are not applied anywhere; the category delete confirmation says the server does not check for permissions inside. AD2-002, AD2-057.
- **F307** — (Bug, both, Medium) The Permissions form only offers a fixed list of Laravel-era route names (`slider/.GET`, `client/.GET`…), while the .NET gate checks `{resource}.{action}` keys (`slider.index`…). Permissions created in the UI never grant anything, and re-picking a route for a seeded permission silently breaks that right for every role (cannot be restored from the UI). AD2-026, AD2-031, AD2-122.
- **F308** — (Design-convention, BE, Low) Raw-key / Arabic messages on role, manager and FE-9 answers. AD2-004, AD2-010, AD2-013, AD2-046, AD2-071, AD2-076, AD2-113.
- **F309** — (Design-convention, BE, Low) Roles can never be deleted (Laravel's always-true "has users" check is kept), even unused ones. AD2-013..015.
- **F317** — (Design-convention, BE, Low) For the superadmin, `get_my_permissions` answers 422 and `admin_side_bar` answers `[]`. AD2-132.

## Traceability

| Feature / endpoint (METHOD path) | Story | Case IDs | Status |
|---|---|---|---|
| GET /api/dashboard/role (`page`) | S-031 | AD2-001, AD2-091, AD2-100 | COVERED |
| POST /api/dashboard/role | S-031 | AD2-003..009 | COVERED |
| GET /api/dashboard/role/{role} | S-031 | AD2-010, AD2-016..018 | COVERED |
| PUT/PATCH /api/dashboard/role/{role} (sent as POST + `_method=PUT`) | S-031 | AD2-010, AD2-011, AD2-121 | COVERED |
| DELETE /api/dashboard/role/{role} | S-031 | AD2-013..015 | PARTIAL (F309) |
| GET /api/dashboard/role_not_paginated (admin form) | S-031 | AD2-070, AD2-097 | COVERED |
| GET /api/dashboard/permission (`page`) | S-031 | AD2-020, AD2-021, AD2-093 | COVERED |
| POST /api/dashboard/permission | S-031 | AD2-022..029 | PARTIAL (F307) |
| GET /api/dashboard/permission/{permission} | S-031 | AD2-030, AD2-035 | COVERED |
| PUT/PATCH /api/dashboard/permission/{permission} | S-031 | AD2-030..032 | PARTIAL (F307) |
| DELETE /api/dashboard/permission/{permission} | S-031 | AD2-033, AD2-034 | COVERED |
| GET /api/dashboard/permission_not_paginated | S-031 | AD2-136 | GAP (no live UI) |
| GET /api/dashboard/permission_category_not_paginated (role & permission forms) | S-032 | AD2-003, AD2-022, AD2-092, AD2-123 | COVERED |
| GET /api/dashboard/permission_label (`page`) | S-032 | AD2-040, AD2-095 | COVERED |
| POST /api/dashboard/permission_label | S-032 | AD2-041..043, AD2-096 | COVERED |
| GET /api/dashboard/permission_label/{id} | S-032 | AD2-044 | COVERED |
| PUT/PATCH /api/dashboard/permission_label/{id} | S-032 | AD2-044 | COVERED |
| DELETE /api/dashboard/permission_label/{id} | S-032 | AD2-045..047, AD2-058, AD2-059 | COVERED |
| GET /api/dashboard/permission_label_not_paginated (category form) | S-032 | AD2-054, AD2-094 | COVERED |
| GET /api/dashboard/permission_category (`page`) | S-032 | AD2-050, AD2-102 | COVERED |
| POST /api/dashboard/permission_category | S-032 | AD2-051..054 | COVERED |
| GET /api/dashboard/permission_category/{id} | S-032 | AD2-055 | COVERED |
| PUT/PATCH /api/dashboard/permission_category/{id} | S-032 | AD2-055 | COVERED |
| DELETE /api/dashboard/permission_category/{id} | S-032 | AD2-056..059 | COVERED |
| Side-bar ordering of new label/category (`ordering` = last) | S-032 | AD2-048, AD2-060 | GAP (no live UI; API fallback) |
| GET /api/dashboard/managers (`keyword`, `page`) | S-030 | AD2-065..069, AD2-097 | COVERED |
| POST /api/dashboard/managers | S-030 | AD2-070..078, AD2-084 | COVERED |
| GET /api/dashboard/managers/{manager} | S-030 | AD2-079, AD2-085, AD2-098 | COVERED |
| PUT/PATCH /api/dashboard/managers/{manager} | S-030 | AD2-079..082, AD2-086 | COVERED |
| DELETE /api/dashboard/managers/{manager} | S-030 / FE-2 | AD2-083, AD2-084 | COVERED |
| GET /api/dashboard/managers/{manager}/active | S-030 | AD2-133 | GAP (no live UI; AN-9 call removed) |
| GET /api/dashboard/managers_without_pagination | S-030 | AD2-134 | GAP (no live UI) |
| GET /api/dashboard/users | S-030 | AD2-135 | GAP (no live UI) |
| GET /api/dashboard/get_my_permissions | S-030 / R-03 | AD2-130, AD2-132 | GAP (no live UI) |
| GET /api/dashboard/get_my_control_permissions | S-030 / R-03 | AD2-130, AD2-132 | GAP (no live UI) |
| GET /api/dashboard/admin_side_bar | S-030 / R-03 | AD2-048, AD2-060, AD2-131, AD2-132 | GAP (no live UI) |
| GET /api/dashboard/countries (admin form phone code) | S-016 | AD2-070, AD2-075 | COVERED |
| Permission gate: role/permission/permission_category/permission_label/managers keys superadmin-only | R-03 / FE-1 | AD2-090..105 | PARTIAL (F300) |
