# Functional Tests — Admin Delivery & Finance: Delivery men, Assign / Print, Mark delivered, Vendor statements, Cash collections, Coupon audience, City country filter (Vue Admin)

## Story objective

Ewan's own couriers ("delivery men") take store orders to clients. Staff keep the list of delivery men, assign open
orders to one of them, print his delivery sheet (one block per order with a QR code the client scans to confirm
receipt), and may mark an order delivered when the client cannot confirm. The accountant follows the money: what Ewan
owes each vendor (store) and the payouts made to it, the cash couriers hand in for cash-on-delivery orders, and the
withdrawal requests of clients and stores. Marketing can aim a coupon at chosen users or segments. Stories F-01 … F-05,
F-08 and Z-01 (city filter).

**Status of the screens today:** the backend for every row below is built and tested; the **Admin screens are not built
yet** (front-end handoffs FE-39 … FE-43, FE-46, listed in `frontend-handoff/FE-47-consolidated.md`). Every case is
written as the intended UI flow and tagged `[gap]`; the **"Check today"** line in a case is what a tester can verify
now without the screen (through the API with a REST client and a staff token — the only API-level steps in this
suite). When the screens ship, run the UI steps and drop the "Check today" line.

Terms: **delivery man** = an Ewan courier record (name, phone, active flag; he has no app login). **Delivery sheet** =
the printable list of his open orders. **Receipt code / QR** = a short code per order, printed on the sheet; the client
types or scans it to confirm delivery. **Vendor** = a store (provider account). **Balance** = what Ewan owes the vendor
now. **Cash collection** = the cash a courier hands in for one delivered cash order.

| Intended screen | Intended route | How it should be reached | Backend |
|---|---|---|---|
| Delivery men | `/delivery-agents` | Sidebar > Orders > Delivery men | `dashboard/delivery_agents*` |
| Delivery sheet (print) | `/delivery-agents/:id/sheet` | "Print sheet" on a delivery man | `dashboard/delivery_agents/{id}/sheet` |
| Orders list: courier filter + column + bulk assign | `/orders` (existing) | Sidebar > Orders > Orders | `dashboard/orders?delivery_agent_id=`, `orders/assign_delivery_agent`, `orders/unassign_delivery_agent` |
| Order details: "Mark delivered" | `/orders/show/:id` (existing) | Order number | `dashboard/orders/{id}/mark_delivered` |
| Vendor statements | `/accounting/vendors`, `/accounting/vendors/:id` | Sidebar > Finance > Vendor statements | `dashboard/accounting/vendors*` |
| Cash collections | `/cash-collections` (tabs To collect / Collected) | Sidebar > Finance > Cash collections | `dashboard/cash_collections*` |
| Coupon form: audience | `/coupons/form[/:id]` (existing) | Marketing > Coupons | `dashboard/coupon` (`audience`, `user_ids[]`, `segments[]`) |
| Cities list: country column + filter | `/cities` (existing) | Settings > Cities | `dashboard/cities?country_id=` |

> **Tags:** `[built]` run it now · `[partial]` works but not as intended · `[gap]` screen not built — write-up of the
> intended flow (FE-47). **Accounts:** `superadmin@ewan.test`, `admin@ewan.test`, `accountant@ewan.test` (demo password,
> README). **Check today** steps use `Authorization: Bearer <staff token from POST /api/dashboard/login>` and
> `Accept-Language: en`.

---

## A. Delivery men (F-01, FE-39)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD8-001 | [gap] List opens | Superadmin: Sidebar > Orders > Delivery men. **Check today:** `GET /api/dashboard/delivery_agents`. | Table Name · Phone · Active · Orders · Added on, 10 a page, newest first. Today: 200 with `data[]`, `links`, `meta.per_page = 10`. | ☐ |
| AD8-002 | [gap] Search by name or phone | Type part of a name, then part of a phone number. **Check today:** `?keyword=`. | Only matching delivery men; clearing restores the list. | ☐ |
| AD8-003 | [gap] Active filter | Filter Active = Yes, then No. **Check today:** `?is_active=1` / `0`. | Only active / only inactive rows. | ☐ |
| AD8-004 | [gap] Add a delivery man | Add: Name "Courier QA 1", country code 966, phone `512345671`, Active on → Save. **Check today:** `POST /api/dashboard/delivery_agents`. | "added successfully"; the row is first in the list with 0 orders. | ☐ |
| AD8-005 | [gap] Required fields | Save with Name empty; then with phone empty. | Inline required errors on each; nothing saved (422 `errors.name` / `errors.phone`). | ☐ |
| AD8-006 | [gap] Phone length per country (BVA) | Code 966 with 8 digits, then 9, then 10; code 20 with 10 digits. | 966: 9 digits accepted, 8 and 10 refused; 20: 10 accepted. | ☐ |
| AD8-007 | [gap] Duplicate phone refused | Add a second delivery man with the phone of AD8-004. | Refused with "already taken" on phone; no duplicate. | ☐ |
| AD8-008 | [gap] Edit | Open AD8-004's man → change the name → Save. **Check today:** `PATCH …/{id}` with `name` only. | "update successfully"; other fields unchanged. | ☐ |
| AD8-009 | [gap] Deactivate / reactivate | Toggle Active off, then on. | He disappears from the assign picker while inactive (see AD8-016) and returns when active. | ☐ |
| AD8-010 | [gap] Delete an unused one | Delete a delivery man with no orders. | Confirm dialog → "deleted successfully"; row gone. | ☐ |
| AD8-011 | [gap] Delete refused with history | Delete a delivery man who has (had) an order. **Check today:** `DELETE` answers 422 `{status: fail, messages}`. | A popup shows the server's message (deactivate instead); row stays. | ☐ |
| AD8-012 | [gap] Unknown id | Open `/delivery-agents/999999`. | Not-found state; API 404. | ☐ |

## B. Assign orders, courier filter, delivery sheet (F-02, FE-40)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD8-013 | [gap] Courier column and filter | Orders list: filter "Delivery man" = Courier QA 1; then "Not assigned". **Check today:** `GET /api/dashboard/orders?delivery_agent_id={id}` / `=none`. | Only his orders / only orders without one; each row shows the courier's name. Today each order carries `delivery_agent`, `assigned_at`. | ☐ |
| AD8-014 | [gap] Assign several orders | Tick 2 orders in Preparing → "Assign to delivery man" → pick Courier QA 1 → confirm. **Check today:** `POST /api/dashboard/orders/assign_delivery_agent` `{delivery_agent_id, order_ids: [a,b]}`. | "update successfully"; both rows show him; `data.count = 2`. | ☐ |
| AD8-015 | [gap] Assign refused in a wrong status | Try to assign a Finished order and a Client cancel order. | Refused per order with "This order cannot be assigned to a delivery man in its current status"; nothing changes. | ☐ |
| AD8-016 | [gap] Inactive courier not offered | Deactivate Courier QA 1, open the assign picker. **Check today:** `GET /api/dashboard/delivery_agents_without_pagination`. | He is not in the picker (active only, by name); assigning him by id is refused. | ☐ |
| AD8-017 | [gap] Limits on the selection (BVA) | Assign 0 orders; then the same order twice. | Refused ("order_ids" required / distinct); 1–100 orders accepted. | ☐ |
| AD8-018 | [gap] Remove the delivery man | Tick an assigned order → "Remove delivery man". **Check today:** `POST …/unassign_delivery_agent`. | Courier column empty; the order leaves his sheet. | ☐ |
| AD8-019 | [gap] Print the delivery sheet | On Courier QA 1 → "Print sheet". **Check today:** `GET /api/dashboard/delivery_agents/{id}/sheet`. | Printable page: header with his name and printed time; one block per open order (client, address, items, amount to collect, **QR** with the receipt code under it), oldest assignment first; totals at the bottom; browser print dialog. | ☐ |
| AD8-020 | [gap] Amount to collect | Sheet with one unpaid cash order and one card-paid order. | Cash order: amount = order total; card order: 0; total to collect = the cash order's total. | ☐ |
| AD8-021 | [gap] Delivered orders leave the sheet | Client confirms one order (CA4-001), reprint. | That order is gone from the sheet. | ☐ |

## C. Mark delivered by staff (F-03, FE-41)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD8-022 | [gap] Mark delivered | Order with a delivery man, status In the way → "Mark delivered" → confirm. **Check today:** `POST /api/dashboard/orders/{id}/mark_delivered`. | "The order was marked as delivered"; status Delivered, paid; timeline shows Delivered done. | ☐ |
| AD8-023 | [gap] Refused without a courier or in other statuses | Try on a Pending order and on an order without a delivery man. | Button hidden / refused with an `order` error; status unchanged. | ☐ |
| AD8-024 | [built] Timeline marks every passed step | Open an order delivered via the store steps (Preparing → Exit from the store → In the way → Delivered). | Every passed step shows Done (whoever changed it); skipped steps stay Not started. | ☐ |

## D. Vendor statements and payouts (F-04, FE-42)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD8-025 | [gap] Vendor list | Accountant: Finance > Vendor statements. **Check today:** `GET /api/dashboard/accounting/vendors`. | 15 a page, highest balance first; columns orders, sales, commission (negative), returns (negative), cash collected, paid, balance. | ☐ |
| AD8-026 | [gap] Period filter | Pick From 2026-11-01 To 2026-11-30. **Check today:** `?from=2026-11-01&to=2026-11-30`. | Period figures change; **Balance stays all-time**. | ☐ |
| AD8-027 | [gap] Bad period refused | From after To; From = "abc". | Inline errors on From/To (422 `errors.from` / `errors.to`). | ☐ |
| AD8-028 | [gap] Keyword and "owed only" | Search a store name; tick "owed only". **Check today:** `?keyword=` / `?has_balance=1`. | Matching vendors; only vendors with a balance > 0. | ☐ |
| AD8-029 | [gap] Statement page | Open a vendor. **Check today:** `GET …/vendors/{id}`. | Figure cards + ledger table (sale, commission, reversal, payout lines with signed amounts), 20 a page. A client id → 404. | ☐ |
| AD8-030 | [gap] Record a payout | "Record payout": amount = balance (pre-filled), method Bank transfer, reference "TRX-1" → Save. **Check today:** `POST …/vendors/{id}/payouts`. | "Payout recorded"; balance drops to 0; a payout line appears in the ledger. | ☐ |
| AD8-031 | [gap] Payout limits (BVA) | Amount 0; 0.001; balance + 0.01; method "cheque". | Refused each time with a clear field error; balance unchanged. | ☐ |
| AD8-032 | [gap] Payout permission | Sign in as a custom role with `accounting.index` only. | List and statement open; "Record payout" hidden; the API answers 403 to a payout. | ☐ |

## E. Cash collections (F-05, FE-43)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD8-033 | [gap] To collect | Accountant: Finance > Cash collections > To collect. **Check today:** `GET /api/dashboard/cash_collections/pending`. | Delivered/finished **cash** orders with no collection, oldest delivery first, with courier, client, store, total. Card orders and undelivered orders are absent. | ☐ |
| AD8-034 | [gap] Filter by courier | Filter = Courier QA 1; then "No courier". | Only his orders / only orders without one. | ☐ |
| AD8-035 | [gap] Record the exact amount | Record on an order of 120: amount 120 → Save. **Check today:** `POST /api/dashboard/cash_collections`. | "Cash collection recorded"; the order leaves To collect and shows in Collected with difference 0. | ☐ |
| AD8-036 | [gap] A different amount needs a note | Record 100 on an order of 120 without a note; then with note "short 20". | Without note: refused (`note` required); with note: saved, difference −20. | ☐ |
| AD8-037 | [gap] Record once | Record again on the same order. | Refused (`order_id`): already recorded. | ☐ |
| AD8-038 | [gap] Correct a collection | In Collected, "Correct" a row: amount 120, note "found 20". **Check today:** `POST …/{id}/correct`. | "Cash collection corrected"; the list shows the new row (corrects the old); correcting the old row again is refused. | ☐ |
| AD8-039 | [gap] Totals | Collected tab filtered to a courier and a date range. | Totals expected / collected / difference match the rows. | ☐ |
| AD8-040 | [gap] Vendor statement shows cash | After AD8-035 open that store's statement. | "Cash collected" includes the 120. | ☐ |

## F. Withdrawals — requester side and notices (F-05)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD8-041 | [built] A provider's request notifies staff | Provider portal: request a withdrawal (PP3-001); then open the admin bell. | A new "withdrawal" notification for the provider's request (like a client's). | ☐ |
| AD8-042 | [built] Decision reaches the requester | Admin: Withdrawals → accept one request, reject another with reason "missing IBAN". | The requester gets a notification (and push): accepted / rejected: missing IBAN (CA4-020, PP3-002). | ☐ |

## G. Coupon audience (F-08, FE-46)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD8-043 | [gap] Audience picker | Add coupon: Audience = Everyone / Chosen users / Segments. **Check today:** `POST /api/dashboard/coupon` with `audience`. | Everyone = as today; Chosen users shows a user search; Segments shows New customers / Clients / Providers checkboxes. | ☐ |
| AD8-044 | [gap] Chosen users required | Audience = Chosen users, no user picked → Save. | Refused (`user_ids` required); nothing saved. | ☐ |
| AD8-045 | [gap] Staff cannot be targeted | Pick a staff account id (API). | Refused (`user_ids.0`). | ☐ |
| AD8-046 | [gap] Segments required and known | Audience = Segments with none ticked; then segment "vip" via API. | Refused each time. | ☐ |
| AD8-047 | [gap] Edit shows the audience | Open a targeted coupon. **Check today:** `GET /api/dashboard/coupon/{id}` ends with `audience`, `user_ids`, `segments`. | The form shows the saved audience. | ☐ |
| AD8-048 | [gap] Targeted users notified once | Save an active coupon for client1 → save it again → add client2. | client1 gets one "A coupon for you" notification; client2 gets one after being added (CA4-030). | ☐ |
| AD8-049 | [gap] Inactive or ended coupon not announced | Save a targeted coupon inactive, or with an end date in the past. | No notification; switching it on later announces it. | ☐ |
| AD8-050 | [built] Untargeted coupons unchanged | Existing coupon screens (AD7-046 … AD7-062) on an "everyone" coupon. | Behave as before. | ☐ |

## H. Cities: country column and filter (Z-01, F422)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD8-051 | [gap] Country column | Settings > Cities. **Check today:** `GET /api/dashboard/cities` — each item has `country_id`. | A Country column (name from the countries list). | ☐ |
| AD8-052 | [gap] Filter by country | Pick Saudi Arabia. **Check today:** `?country_id=1`; `?country_id=` (no filter); `?country_id=abc` (empty). | Only that country's cities. | ☐ |

## I. Roles & permissions (run as non-superadmin)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD8-053 | [gap] Accountant | Sign in as accountant. | Sees Delivery men (read only), Vendor statements (with payouts), Cash collections; no add/edit/delete on delivery men, no assign. API: writes on delivery men 403; accounting and cash collections 200. | ☐ |
| AD8-054 | [built] New keys in the role editor | Superadmin: Roles → edit a role. | The permission tree has "Delivery men" (`delivery_agents.*`), "Assign a delivery man to Orders" (`orders.assign_delivery`), "Vendor statements" (`accounting.*`), "Cash collections" (`cash_collections.*`). | ☐ |
| AD8-055 | [built] Role without the keys | A custom role without them calls the routes (API). | 403 on each; other tokens (client/provider) 401. | ☐ |

## Integration with other screens

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD8-056 | [gap] Assign → sheet → client confirms → cash → statement | Assign a cash order to a courier (AD8-014), print his sheet (AD8-019), client confirms with the sheet's code (CA4-001), record the cash (AD8-035), open the store's statement (AD8-040). | The order leaves the sheet, appears in To collect, then in Collected; the statement shows the sale, commission and cash. | ☐ |
| AD8-057 | [built] Store cannot deliver a courier order | Provider portal: try "Delivered" on an order with a delivery man (PP3-004). | Refused; the client confirms instead (CA4-001) or staff override (AD8-022). | ☐ |

## Known limitations (report, don't pass)

- **FE-39 … FE-43, FE-46** — the Admin screens for these features are not built (FE-47); all `[gap]` cases are expected
  to fail in the UI today. They are not new findings.
- **F422** — the cities filter needs the Admin column/filter (FE-47); the backend is done.

## Traceability

| Feature / endpoint (METHOD path) | Story | Case IDs | Status |
|---|---|---|---|
| GET /api/dashboard/delivery_agents (keyword, is_active, page) | F-01 | AD8-001…003 | GAP (FE-39) |
| GET /api/dashboard/delivery_agents_without_pagination | F-01/F-02 | AD8-016 | GAP (FE-40) |
| GET /api/dashboard/delivery_agents/{id} | F-01 | AD8-008, AD8-012 | GAP (FE-39) |
| POST /api/dashboard/delivery_agents | F-01 | AD8-004…007 | GAP (FE-39) |
| PUT/PATCH /api/dashboard/delivery_agents/{id} | F-01 | AD8-008, AD8-009 | GAP (FE-39) |
| DELETE /api/dashboard/delivery_agents/{id} | F-01 | AD8-010, AD8-011 | GAP (FE-39) |
| POST /api/dashboard/orders/assign_delivery_agent | F-02 | AD8-014…017 | GAP (FE-40) |
| POST /api/dashboard/orders/unassign_delivery_agent | F-02 | AD8-018 | GAP (FE-40) |
| GET /api/dashboard/orders?delivery_agent_id= (+ courier fields) | F-02 | AD8-013 | GAP (FE-40) |
| GET /api/dashboard/delivery_agents/{id}/sheet | F-02 | AD8-019…021 | GAP (FE-40) |
| POST /api/dashboard/orders/{id}/mark_delivered | F-03 | AD8-022, AD8-023 | GAP (FE-41) |
| Order timeline marks (`order_status`) | F-03 | AD8-024 | COVERED |
| GET /api/dashboard/accounting/vendors (from, to, keyword, has_balance) | F-04 | AD8-025…028 | GAP (FE-42) |
| GET /api/dashboard/accounting/vendors/{id} | F-04 | AD8-029 | GAP (FE-42) |
| POST /api/dashboard/accounting/vendors/{id}/payouts | F-04 | AD8-030…032 | GAP (FE-42) |
| GET /api/dashboard/cash_collections/pending | F-05 | AD8-033, AD8-034 | GAP (FE-43) |
| POST /api/dashboard/cash_collections | F-05 | AD8-035…037 | GAP (FE-43) |
| POST /api/dashboard/cash_collections/{id}/correct | F-05 | AD8-038 | GAP (FE-43) |
| GET /api/dashboard/cash_collections (totals) | F-05 | AD8-039 | GAP (FE-43) |
| Provider withdrawal → staff notice; decision → requester notice | F-05 | AD8-041, AD8-042 | COVERED |
| POST/PUT /api/dashboard/coupon (audience, user_ids, segments) + notices | F-08 | AD8-043…049 | GAP (FE-46) |
| GET /api/dashboard/coupon/{id} (audience fields) | F-08 | AD8-047 | GAP (FE-46) |
| GET /api/dashboard/cities (country_id, filter) | Z-01 | AD8-051, AD8-052 | GAP (FE-47 F422) |
| Permission keys `delivery_agents.*`, `orders.assign_delivery`, `accounting.*`, `cash_collections.*` | F-01…F-05 | AD8-053…055 | PARTIAL (screens FE-39…43; keys COVERED) |
