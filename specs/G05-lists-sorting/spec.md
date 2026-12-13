# Feature Specification: G-05 — provider lists: opt-in pages, oldest-first, refusal message

**Story:** G-05 · **Branch:** `g05-lists-sorting` (from `main` @ 19d6238) · **Scope:** extend-only, no migration ·
**Input:** front-end tickets D14, D15, D16 (`docs/handoff/fe-reply-2026-12-13-triage.md`); rev 4 §2; owner delegation 2026-12-09.

## Ground check (exists vs missing)
| Item | .NET before | Gap |
|---|---|---|
| `GET provider/categories/{category_id?}` (`CategoryEndpoints.Browse`, `ProviderLinks`) | Every main category of the store with its subs; no `meta`. | D14. |
| `GET {client,provider}/wallet_transations`, `/all_transations` (`WalletEndpoints.HistoryAsync`, `ListWalletTransactions`) | Every movement; `wallet_transations` adds `balance`, `currency`. Flutter uses the **client** routes without `page` (`view/wallet/bloc/bloc.dart:58,117`). | D14 (provider). |
| `POST provider/change_status/{order_id}` (`ProviderOrderEndpoints.ChangeStatus`, `ChangeProviderOrderStatus`) | A status that passes `in:` but has no provider transition → 200 `{"status":"fail","data":null,"message":""}`; an order not in an allowed status → 404. | D15: empty message. |
| `GET provider/orders` (`ListProviderOrders` → `OrderQueries.Page`, newest first, shared with client and dashboard lists) | No `sorted`. Laravel: `latest()` only. | D16. |
| `GET v2/provider/own_products` (`OwnProductHandlers`, `sorted` switch `OwnProductFeatures.cs:155-161`) | `most_popular`, `least_popular`, else newest first. Laravel accepted `old_to_new` but still ordered newest first (`V2/Provider/Product/OwnProductsController.php:68-72`). | D16. |

Classification: **extend-only**.

## Clarifications (self-answered under the owner's delegation)
- **Decision 1 (D14 opt-in):** on the **provider** routes only, when `page` is sent the list is paginated with Laravel's paginator keys (`links`, `meta` with `total`, `last_page`, …; 15 a page as `provider/orders`), keeping the other keys (`status`, `message`, and `balance`/`currency` on `wallet_transations`); without `page` the answer is unchanged. Client wallet routes unchanged (the mobile app). Reason: no consumer is affected unless it asks.
- **Decision 2 (D15):** the refused change keeps HTTP 200 and `status: "fail"` (the shipped app may read it; changing to 422 waits for confirmation from the Flutter side, recorded in open-points) and fills `message` with new key `api.orders.status_not_allowed_for_store` (ar «لا يمكن للمتجر تغيير الطلب إلى هذه الحالة», en "The store cannot move the order to this status."). The 404 for an order in another status is unchanged.
- **Decision 3 (D16):** `sorted=old_to_new` on `provider/orders` orders by `created_at`, then id, ascending; on `v2/provider/own_products` (and V1) the same ascending order. Other values keep today's behaviour. This differs from Laravel for own products (it ignored the value) — a bug fix under rev 4 §2.
- **Decision 4:** goldens are not edited; differences go to `deltas/G-05.json` (expected only for D15's message, if recorded).
- **Decision 5 (implementation):** "`page` is sent" means the key is present in the query (Laravel's `$request->has('page')`); its value goes through `LaravelPaginator.CurrentPage`, so an unreadable one is page 1. The guest branch of `provider/categories` never pages (no store, and decision 1 names the store's list). Paged categories keep `message: null`, as the unpaged answer.
- **Decision 6 (implementation):** a paged `wallet_transations` lists every movement (15 a page, newest first); the "latest four" cap belongs to the unpaged shape only — a page of the four latest would make `meta.total` meaningless.
- **Decision 7 (implementation):** the D15 → 422 follow-up cannot be an `open` row: Z-01 is delivered and the register fence (`OpenPointsRegisterTests`) allows no open row after it. It is recorded as row `G05-D15-422` (`fe-handoff`, `wont-fix` with the reason and the question in FE-51), to be reopened as a new story when the Flutter side confirms.

## Requirements
FR-1 = D1 (three provider routes), FR-2 = D2, FR-3 = D3 (both lists), FR-4 FE-51 note, FR-5 tests per route with and without `page` / `sorted`, red demos for the sort (filtering/ordering logic).

## Success criteria
SC-1 build 0 warnings, format clean · SC-2 G05 facts green · SC-3 affected categories (wallet, provider categories, provider orders, own products) green · SC-4 coverage gate · SC-5 replay green · SC-6 open-points D14–D16 closed, the 422 question kept open, FE-51 written.
