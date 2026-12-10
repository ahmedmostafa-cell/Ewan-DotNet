# FE-43 — Cash collections; own withdrawals and decision notices (F-05)

Nothing existing is renamed. New keys (Finance → "Cash collections"): `cash_collections.index`, `.store`, `.update` —
the accountant has all three.

| Route | Key | Query / body | Answer |
|---|---|---|---|
| `GET dashboard/cash_collections/pending` | `cash_collections.index` | `delivery_agent_id` (id or `none`), `page` | paginator (15), oldest delivery first: `{id (order), total, delivered_at, delivery_agent {id, name, phone}\|null, client {id, name}, provider {id, name}}`; top-level `totals {count, expected}` |
| `POST dashboard/cash_collections` | `cash_collections.store` | `order_id`, `collected_amount` (≥ 0, 2 decimals), `note` (required when the amount ≠ the order total) | `{data: <collection>, message: "Cash collection recorded"}`; 422 `errors.order_id` (not a delivered/finished cash order, or already collected), `errors.note`, `errors.collected_amount` |
| `POST dashboard/cash_collections/{id}/correct` | `cash_collections.update` | `collected_amount`, `note` (required) | `{data: <new collection, corrects_id = id>, message: "Cash collection corrected"}`; 422 `errors.collection` when that row was already corrected (correct the latest); 404 unknown |
| `GET dashboard/cash_collections` | `cash_collections.index` | `delivery_agent_id` (id or `none`), `from`, `to` (collected date), `page` | paginator (15) of live collections, newest first; top-level `totals {expected, collected, difference}` |
| `GET client/withdrawals`, `GET provider/withdrawals` | the signed-in account | `page` | paginator (10) of own requests: `{id, amount, status (pending\|accepted\|rejected), status_trans, rejected_reason, created_at}` |

**Collection:** `{id, order_id, delivery_agent|null, expected_amount, collected_amount, difference, collected_at
(Y-m-d H:i Riyadh), recorded_by {id, name}, note, corrects_id}`.

**Notifications:**
- On accept/reject the requester gets a database notification `notify_type: withdrawal`, `notify_status:
  accepted|rejected`, `notify_id: <request id>`, title/body ar+en (the reject reason after a colon), and a push with the
  same data. The provider dashboard and client app should open the withdrawals list from it.
- A **provider's** withdrawal request now notifies the staff exactly like a client's (`notify_type: withdrawal`).

**Vue Admin:** Finance → "Cash collections": tab "To collect" (pending, filter by courier, record dialog per order,
amount pre-filled with the total, note required when different), tab "Collected" (list, filters, totals, "Correct"
action on each row). **Provider dashboard / client app:** a "My withdrawal requests" list with status and reason.
