# Feature Specification: S-044 — client orders (list, show, cancel) and the dashboard client's orders

**Story:** S-044 · **Branch:** `p28-client-orders` (stacked on S-043) · **Scope:** extend-only (no migration)

## Ground check (exists vs missing)
- Exists: `orders` (status, pay type, `is_payment`, totals, `reject_reason_id`, `reject_reason`), `order_items`, `order_status_history`, `payments` / `payment_allocations`, `refunds` (operation key unique), `wallets` / `wallet_transactions`, `order_returns` (empty until S-047), `reject_reasons`; S-043's client `OrderResource` printer (`ClientOrderEndpoints.Order`) and `ClientOrderLoader`; `INotificationWriter`, `IPushNotifier`; `LaravelPaginator`; dashboard permission map entry `client_orders/{id}` → `client.index`.
- Missing: the 4 routes; `SimpleOrderResource` printer; list filters; the cancel command (stock back, refund, notification).

Laravel (origin/release): `Api/Client/Order/OrderController@index|show|changeStatus` (+ `clientCancel`, `addTotalPrice`, `returnQuantity`), `Api/Provider/Order/ChangeStatusRequest` (used by the client route), `Api/Client/Order/SimpleOrderResource`, `Api/Dashboard/Client/ClientController@clientOrders`.

| Route | Laravel |
|---|---|
| `GET client/orders` | the user's orders, filters `from_date`/`to_date` (`whereDate`), `status` (`canceled` = the 3 cancel statuses, `returned` = returned orders, else exact), `provider_id`; `latest()->paginate()` but printed as `{data, status, message, available_status}` (no meta) |
| `GET client/orders/{id}` | own order → `OrderResource`; else 404 |
| `POST client/orders/cancel_order/{order_id}` | `ChangeStatusRequest`, then only `client_cancel` acts: own **pending** order (else 404) → `client_cancel`, reason stored, provider notified (database + FCM), stock back, card/wallet orders credited to the wallet; any other valid status → 200 `{status fail, data null, message ""}` |
| `GET dashboard/client_orders/{id}` | `User::findOrFail`; filters `pay_type`, dates, `status` (exact), `user_id`, `provider_id`; paginated `OrderResource` collection + `status`, `message`, `profit` (sum of `app_price` of all the user's orders) |

## Clarifications (self-answered, loop policy — owner may revisit)
- **Decision 1:** lists are ordered `created_at` desc, then id desc (Laravel's `latest()` left the orders of one checkout — same second — in undefined order).
- **Decision 2:** `status=returned` lists orders with a return (`order_returns`); none exist until S-047. An unreadable date is MySQL's `0000-00-00` (recorded): as `from_date` it bounds nothing, as `to_date` it matches nothing.
- **Decision 3:** `show` prints the order alone (as `is_payment` does), not the checkout projection.
- **Decision 4 (R-01 §7.6/§8.4 — refunds):** cancelling refunds **only what was captured for that order**: each captured allocation of the order not yet refunded becomes a `refunds` row (operation key `<reason>:<order>:<allocation>`, `succeeded`) credited to the client's wallet as a `charge` transaction (the type the app shows). Laravel credited the order total for every card or wallet order — **including an unpaid card order**, creating money. A cash or unpaid order refunds nothing. A missing wallet is created.
- **Decision 5:** the cancel is a conditional update (`pending` → `client_cancel`); losing a race with the provider (no longer pending) answers 404 like Laravel's `firstOrFail`. Stock goes back to the listing variant **and** its product variant (S-043 decision 7 took both; Laravel returned only the listing's).
- **Decision 6:** kept from Laravel: the request rules (`status` in the 8 statuses; for `client_cancel` and `provider_reject` a reason is required — `rejected_reason` string 2–225 or `reject_reason_id` existing; the misspelt `'provider_cancel '` makes no reason required for `provider_cancel`); the free text is stored in `reject_reason` (printed as `provider_reject_reason`), `user_cancel_reason` stays null; the coupon use is not given back; only the provider is notified (no staff copy); message `dashboard.provider.order.client_cancel`.
- **Decision 7:** the provider's notification: database `ChangeOrderStatusNotification` (same shape as S-043's, `notify_status` client_cancel, texts `…notifications.{title|body}.client_cancel`) and an FCM push with the locale's title/body.
- **Decision 8:** the dashboard list's `OrderResource` uses the staff user as the viewer (`is_rated` 0 — Laravel read `auth('api')`, the staff account); `profit` is the unfiltered sum over the user's orders.
- **Decision 9:** `SimpleOrderResource.media`: the first image (lowest id, product or variant level) of each line's product; lines of a gone product add none.

## Requirements
- FR-1 the 4 routes with Laravel's URIs, auth (client `auth:api`; dashboard + `client.index`), shapes and messages.
- FR-2 cancel is atomic: status, history row, stock, refunds and wallet credit in one transaction; refunds never exceed the captured allocations (unique operation keys).
- FR-3 golden recorded from Laravel replays on .NET; integration tests cover every branch; 100% line + branch.

## Success criteria
- Golden `S-044/client-orders` replays; `ClientOrderListEndpointTests` (Trait S044) pass; red demos fail; full gate green.
