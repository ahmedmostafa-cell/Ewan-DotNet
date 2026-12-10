# Feature Specification: F-04 — accountant: per-vendor statement and payouts

**Story:** F-04 · **Branch:** `f04-vendor-statement` (stacked on `f03-receipt-confirmation`) · **Scope:** extend-only, no
migration · **Input:** rev 4 §3 (F-04 "Accountant role + per-vendor accounting statement: taken, delivered, collected,
paid to vendor"), R-01 §7.8 (cash collections), §8.6 (vendor earnings ledger: sale, commission, reversals, payouts —
"payouts debit vendor earnings only … no balance can be paid twice"), open points **F303**, **F304**, **F500**
(accountant blocked by lookups), owner delegation 2026-12-09.

## Ground check (exists vs missing)

| Item | Exists | Missing |
|---|---|---|
| Accountant role | R-03 role + `SeedData.AccountantKeys` (orders, returns, rates, clients, providers, wallet, withdrawals, delivery men read) | statement keys |
| Vendor ledger | `vendor_ledger_entries` posted on delivery (`sale`, `commission`; S-045 / F-03) and accepted returns (`sale_reversal`, `commission_reversal`; S-047), unique `source_key` | `payout` entries |
| Payouts | `vendor_payouts` table (amount, method, reference, recorded by, note) | any route |
| Cash | `cash_collections` table (recording is F-05) | read in the statement |
| Lookups | countries/cities/districts/category tree gated by their admin keys (`countries.index` …) | staff read (F303, F304, F500) |

Classification: extend-only; consumer-visible: new routes and keys (FE-42), lookups opened to every staff member.

## Clarifications (self-answered under the owner's delegation, 2026-12-09)
- **Decision 1 (vendors list):** `GET /api/dashboard/accounting/vendors` (key `accounting.index`) — providers (account
  type provider, deleted ones included when they have ledger rows) with, for the period `from`/`to` (dates, Riyadh,
  inclusive, optional): `orders_count` / `orders_total` (orders **taken**: every order of the store created in the
  period that was not cancelled or rejected), `delivered_count` / `sales` (ledger `sale` in the period), `commission`
  (− commission + its reversals), `returns` (− sale reversals), `cash_collected` (cash recorded on the store's orders in
  the period; a correction row replaces the row it corrects, R-01 §7.8), `paid` (payouts in the period), `balance` (all-time ledger sum: owed to the vendor now). Filters
  `keyword` (store name / phone), `has_balance=1` (balance > 0). Paginated 15, ordered by balance desc, then id.
- **Decision 2 (statement):** `GET /api/dashboard/accounting/vendors/{provider}` (`accounting.show`) — the vendor
  (`id, name, store_name, phone_code, phone`), the same figures as decision 1 for the period, and `entries` (the ledger
  rows of the period, newest first, paginated 20: `id, type, type_trans, amount, order_id, return_id, payout {id, method,
  reference, note}|null, created_at`). 404 for an unknown or non-provider id.
- **Decision 3 (payout):** `POST /api/dashboard/accounting/vendors/{provider}/payouts` (`accounting.payout`) — `amount`
  (required, numeric, > 0, ≤ current balance, 2 decimals), `method` (`bank_transfer` | `cash`), `reference` (nullable,
  max 255), `note` (nullable, max 1000). Writes the payout and a `payout` ledger entry (−amount, `source_key`
  `payout:{id}`) in one transaction that first locks the vendor's user row, so two payouts cannot both pass the balance
  check. Answer: the statement summary with message "Payout recorded".
- **Decision 4 (keys):** new resource `accounting` (label Finance): `accounting.index`, `accounting.show`,
  `accounting.payout`; the accountant gets all three. Superadmin as for every key.
- **Decision 5 (lookups, F303/F304/F500):** the read-only reference lists any staff member needs to use the screens
  they are allowed into become **staff** routes: `countries_without_pagination`, `country/{id}/cities`,
  `cities_without_pagination`, `city/{id}/districts`, `districts_without_pagination`, `category_tree`. The paginated
  `countries` list stays `countries.index`: it is the Countries screen, and its key is the side-bar entry (a staff route
  carries no key, so opening it would remove the entry). The profile phone-code picker reads
  `countries_without_pagination` instead (FE-42). Show/create/edit/delete keep their keys. Calls the accountant's screens make to routes it has no key
  for (Home "needs verification" alert, global search over products) stay 403 — the front end must not make them
  without the key (FE-42 lists them; the backend part of F500 is decision 5).
- **Decision 6 (vendor view):** the provider's own earnings view is not in rev 4 §3; not built (FE-42 notes it as a
  possible later story).

## Requirements
- FR-001 Routes of decisions 1–3; one statement query shared by list, show and payout answer.
- FR-002 Keys, labels, accountant grants (decision 4); catalog `ADDITIONS`; approved routes.
- FR-003 Staff lookups (decision 5) in the catalog generator.
- FR-004 Register: F303, F304, F500, DEC-F04 closed; FE-42.

## Success criteria
- SC-001 Integration tests: figures per vendor from a controlled set of orders, ledger rows, cash and payouts; period
  filter; keyword/has_balance; statement entries; payout validation (over balance, method, amount), ledger entry,
  double-submit cannot overdraw; permissions (accountant allowed, plain staff without key 403); lookups for the accountant.
- SC-002 Red demos: payout over balance accepted; cancelled orders counted as taken; balance from the period only;
  accountant lookups refused.
