# FE-42 — Vendor statements and payouts; staff lookups (F-04)

Nothing existing is renamed. New keys (role editor, Finance → "Vendor statements"): `accounting.index`,
`accounting.show`, `accounting.payout` — the accountant has all three. Staff without them get 403; other tokens 401.

| Route | Key | Query / body | Answer |
|---|---|---|---|
| `GET dashboard/accounting/vendors` | `accounting.index` | `from`, `to` (dates `Y-m-d`, optional, Riyadh days), `keyword` (name, phone, store name), `has_balance=1`, `page` | paginator (15) of vendor rows, highest balance first; 422 `errors.from`/`errors.to` for unreadable dates |
| `GET dashboard/accounting/vendors/{id}` | `accounting.show` | `from`, `to`, `page` | `{data: <vendor row>, entries: <paginator (20) of ledger lines>}`; 404 for a non-vendor |
| `POST dashboard/accounting/vendors/{id}/payouts` | `accounting.payout` | `amount` (> 0, at most 2 decimals, ≤ balance), `method` (`bank_transfer` \| `cash`), `reference`, `note` | `{data: <vendor row, all time>, message: "Payout recorded"}`; 422 `errors.amount` ("The amount is more than the vendor's balance") / `errors.method` |

**Vendor row:** `id, name, store_name, phone_code, phone, orders_count, orders_total` (orders taken in the period, not
cancelled/rejected), `delivered_count, sales` (delivered sales), `commission` (negative, net of returned commission),
`returns` (negative), `cash_collected` (cash recorded by couriers' collections on its orders), `paid` (payouts in the
period), `balance` (**all time**: what Ewan owes the vendor now). Money as numbers.

**Ledger line:** `id, type` (`sale`, `commission`, `sale_reversal`, `commission_reversal`, `payout`), `type_trans`,
`amount` (signed), `order_id, return_id, payout {id, method, reference, note}|null, created_at`.

**Vue Admin (`feature/ui-unified-shell`):**
1. Finance → "Vendor statements": the list with a period picker, keyword, "owed only" toggle; totals per column.
2. Statement page: the figures as cards + the ledger table; "Record payout" (dialog: amount pre-filled with the
   balance, method, reference, note) when the role has `accounting.payout`; refresh from `data` after saving.
3. **Accountant lookups (F303, F304, F500):** these are now readable by every staff member — use them for pickers and
   filters: `countries_without_pagination`, `country/{id}/cities`, `cities_without_pagination`, `city/{id}/districts`,
   `districts_without_pagination`, `category_tree`. The **profile phone-code picker** must read
   `countries_without_pagination` (the paginated `countries` list stays the Countries screen, `countries.index`).
4. Do not call routes the role has no key for (they answer 403 and must not push to "access denied"): the Home
   "products need verification" alert (`v2/dashboard/products?needs_verification=1`, `products.index`) and the global
   product search — check `get_my_permissions` first.

A vendor-side earnings view is not part of rev 4 (possible later story).
