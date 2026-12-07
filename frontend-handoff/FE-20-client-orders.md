# FE-20 — Client orders: list, details, cancel (S-044)

**Affects:** Flutter client app (my orders, order details, cancel), Vue dashboard (client → orders tab), provider app (cancel notification) · **Change size:** none required · **Since:** S-044

URLs, request fields and response keys are unchanged (proven against recordings of the Laravel API).

| When | Before (Laravel) | Now | What the user sees |
|---|---|---|---|
| Cancelling an **unpaid card** order | The order total was credited to the wallet (money that was never paid) | Nothing is credited | Wallet unchanged |
| Cancelling a paid order (wallet, or card confirmed with `is_payment`) | The order total credited | That order's paid amount credited, once | Same amount; a second cancel is refused (404) |
| Cancelling one store's order of a multi-store checkout | — (multi-store paid only the last order) | Only that order is cancelled and refunded; the other stores' orders stay | Remaining orders stay pending |
| Cancelling an order the store has just accepted | Could cancel it anyway (race) | 404, as for any non-pending order | The not-found message |
| Cancelling: stock | Returned to the listing | Returned to the listing and the product | — |
| Orders of one checkout in the list | Undefined order (same second) | Newest first, then the higher id | Stable order |
| `GET client/orders/{id}` of a multi-store order | The order | The order (not the whole checkout) | — |

Kept as Laravel: the reason fields (`rejected_reason` / `reject_reason_id`), the `fail` answer for statuses other than `client_cancel`, `provider_reject_reason` carrying the client's reason, `user_cancel_reason` null, the coupon use is not given back, the dashboard `profit` ignores the filters.
