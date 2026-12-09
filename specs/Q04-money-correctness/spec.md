# Feature Specification: Q-04 — money correctness

**Story:** Q-04 · **Branch:** `q04-money-correctness` (from `origin/main` 4564370) · **Scope:** extend-only (no migration)
**Input:** `docs/open-points.md` rows F114 / E1 (escalation), BA-04 (blocked-access), F129, F125 (E-43a), E3 (escalation);
rev 4 §2 ("fix bugs; keep URLs, request fields and response shapes"); owner delegation 2026-12-09 (decide by recommendation).

## Ground check (exists vs missing)
Laravel read with `git show origin/release:<path>`; .NET on 4564370; consumers: Flutter `release` (`git show release:<path>`,
plus the `go_sell_sdk_flutter` 2.4.15 package source in the pub cache).

| Row | Laravel (origin/release) | .NET before | Consumer |
|---|---|---|---|
| F114 / E1 | `Api/Client/Order/OrderController@isPayment` sets `is_payment = paid` and stores `transactionId` with no gateway call; `Api/{Client,Provider}/Wallet/WalletController@charge` credits `amount` for any `transaction_id` (no Tap code anywhere in `app/`, `config/`). | `CheckoutHandlers` (`ConfirmCardPayment`) and `WalletHandlers` (`ChargeWallet`) trust the id; payments rows `needs_review = 1` (S-043 decision 8, S-049 decision 1: an id credits once). No Tap client, no configuration. | `lib/payments/go_sell/go_sell_service.dart:134-140`: the goSell SDK charges in **SAR** (`transactionCurrency`) and the app returns `tapSDKResult['source_id']` — the charge's *source* id, not the charge id (`charge_id`, which the SDK result also carries). Card checkout pays `state.data.totalPrice` (the checkout total); a later payment from the order screen pays that order's total. |
| BA-04 | — | `docs/deploy/README.md` "Waiting on the owner": "Card payments are not verified with Tap today". | — |
| F129 | `ChargeRequest`: `transaction_id required|string`, `amount required|numeric|min:1|max:{max_charge ?: 10000}`; the request runs **after** the app charged the card, so an out-of-limit amount is a 422 and the money is not credited, nor recorded. | Same rule (`ChargeWallet`), same loss. | `view/wallet/components/btns_control_widget.dart:66-73`: amount dialog (no bounds) → Tap SDK → `POST client/charge`. **No call happens before Tap.** On failure `FaildChargeState` is never emitted (`bloc.dart:52`): the user sees nothing. |
| F125 | Cart (`Traits/Cart.php` `calculationItemsPrice`): shipping 0 with a `free_shipping` coupon **or** when `sub_total >= total_product_for_discount_shipping` (≠ 0). Checkout (`Traits/OrderOperation.php` `addProduct` → `shippingCalculation`): coupon only — the threshold is never applied. | Cart `AnswerAsync` applies both; `CheckoutHandlers.OrdersAsync` the coupon only (S-043, E-43a). | Flutter shows the cart's `shipping_price` / `total_price`, then charges the checkout's `total_price` (card) — more than shown. |
| E3 | `Api/Provider/Order/ReturnOrderController.php:74,142,161`: `price = returned_price × order_coupons.coupon_percentage / 100` — the coupon percentage, or for a value coupon `100 − (items − discount)`. | `ReturnHandlers.CreditedPriceAsync`, ported as-is (S-047). | Shown as `accepted_price` / `total_price_after_returned`; credited to the wallet (S-047 decision 4, capped by captured money). |

Classification: extend-only — no schema change (payments already have `needs_review`, `scope`, `currency`,
`gateway_response`); one approved route addition per wallet side; no response shape changes.

## Clarifications (self-answered under the owner's delegation, 2026-12-09)
- **Decision 1 (E1 / F114, verification behind configuration):** a typed Tap client (`ITapGateway` → `TapGateway`,
  named `HttpClient` "tap", 10 s timeout) asks `GET {Tap:BaseUrl}charges/{id}` with `Tap:SecretKey` as Bearer token.
  **Key set:** a payment pays only when the id is unused, Tap reports it `CAPTURED`, in `Tap:Currency` (SAR, the app's
  currency) and for the amount to the cent; anything else — unknown id, declined/initiated, Tap unreachable or slow, an
  unreadable answer — is refused with the existing failure answer (422 `{status: "fail", data: null, message:
  something_went_wrong…}` on both routes). The payment row is `needs_review = 0` and keeps Tap's `id/status/amount/currency`
  in `gateway_response` (no card or customer data). **Key unset:** today's behaviour (accept, `needs_review = 1`) with a
  warning log line per payment. Reason: the owner holds the key (BA-04); the switch must not break today's payments, and a
  refusal on Tap trouble is safer than crediting money we cannot see (the client can retry; the accountant sees the log).
- **Decision 2 (the app sends the source id):** the `release` app posts the SDK's `source_id`, which Tap cannot look up,
  so with the key set every payment from today's app would be refused. The key therefore stays unset until the app sends
  `charge_id` (FE-36 item 1); the runbook (`docs/deploy/README.md` "Tap payment verification") orders the steps. Accepting
  source ids in verified mode was rejected: a source id proves nothing about an amount or a capture.
- **Decision 3 (money taken but refused):** a captured charge the API does not apply — another amount or currency, or a
  capture for an order already paid or cancelled — is kept as an **unallocated** `payments` row (`needs_review = 1`, Tap's
  amount), never credited or moved to another order; the accountant refunds it. Unknown or uncaptured ids keep nothing (no
  money moved). Same rule as S-043's existing "capture for a paid order" row.
- **Decision 4 (which amount an order payment must match):** the checkout's representative order pays the checkout's
  unpaid card orders when the charge equals their sum (the app's checkout flow), else that order alone when it equals its
  own total (the app's order-screen flow), else it is refused (decision 3). Other orders pay only themselves (S-043
  decision 8 unchanged).
- **Decision 5 (F129, limits before the charge):** the app calls nothing before Tap, so a check is added:
  `POST {client,provider}/charge/check` (approved addition, owner S-049) validates `amount` with `charge`'s own rule and
  messages (one declaration, `ChargeRules`/`ChargeMessages`) and answers `{min_charge, max_charge}`; FE-36 item 2 has the app
  call it before opening the payment sheet. **Where the charge already happened** (an older app, or a direct call), the
  out-of-limit `charge` keeps the same 422 answer but first records the money: verified mode keeps Tap's amount only for a
  captured charge; unverified mode keeps the claimed amount (we cannot know) — always uncredited, unallocated,
  `needs_review = 1`. Chosen over crediting it anyway: the limits are a business rule (balances can be withdrawn), and the
  accountant refunds the card; nothing is silently dropped. A repeated post of the same id keeps one row.
- **Decision 6 (F125, one shipping rule):** `OrderMath.FreeShipping(coupon, threshold, subtotal)` is the single rule;
  `CartHandlers.FreeShippingAsync` reads the setting and is called by the cart and the checkout. The checkout tests the
  whole checkout's items subtotal (as the cart does), so every store order of that checkout ships free. Other cart/checkout
  shipping differences (city price × stores in the cart vs per order) are S-041/S-043 decisions and unchanged.
- **Decision 7 (E3, the refund formula):** an accepted line is credited **what the client paid for it**: its returned
  price less its share of the coupon discount its store's order carried — `share = round(min(discount, items) ×
  line / items, 2)`, `credit = max(line − share, 0)` (`OrderMath.ReturnCredit`). The refund stays capped by the order's
  captured, unrefunded money (`OrderMoney.RefundAsync`, S-047 decision 4). Worked examples (unit tests): items 200 with
  10% (20 off), a 50 line → 45 (Laravel: 5); a value coupon of 30 on 60 + 40 + 20 → 45 + 30 + 15 = 90; a coupon above the
  items → 0. VAT and shipping are not refunded on a returned line, as before (returned price = line price; new row
  Q04-N2 → Q-05). The vendor's sale reversal stays at the full line price (coupons are Ewan-funded, R-01 §8.6).
- **Decision 8 (goldens):** no recorded response is edited; measured differences go to `tests/Ewan.ContractTests/deltas/Q-04.json`.
- **Decision 9 (traceability):** as Q-01…Q-03, the `branch:Q-04:*` rows are owned by the route stories (S-043 card
  payment and checkout shipping, S-049 top-ups and the check route, S-047 returns); Q-04 is marked delivered in
  `docs/open-points.md`.
- **Decision 10 (exposed keys):** the `release` app embeds Tap secret keys (live and sandbox). Not copied anywhere here; the
  owner should rotate them and use a fresh key for the server (runbook step 2, FE-36 item 3, row Q04-N1 → Z-01).

## Requirements
- FR-1 card payments and top-ups are verified with Tap when `Tap:SecretKey` is set; refused otherwise (decision 1, 3, 4).
- FR-2 without the key, behaviour is today's (trusted, flagged, logged) (decision 1).
- FR-3 `Tap__SecretKey` configuration slot, compose/.env passthrough, runbook step (BA-04).
- FR-4 `charge/check` validates top-up limits before the charge; out-of-limit charges keep the money for review (decision 5).
- FR-5 checkout applies the cart's free-shipping rule (decision 6).
- FR-6 return credit = line price less its coupon share, capped by captured money (decision 7).
- FR-7 Q04 integration facts per fix (bug case + legitimate case), unit tests for the money math and the Tap client
  (fake handler, no network); red-first demos; goldens replay with deltas; FE-36.

## Success criteria
- SC-1 F114/E1: with the key set, an unknown, declined or mismatching charge id pays nothing; a captured charge of the right
  amount pays and is not flagged; without the key nothing changes.
- SC-2 BA-04: the slot, the runbook and tests of both modes exist; no key is committed.
- SC-3 F129: the app can check limits before charging; money charged past the limits is recorded for review, not lost.
- SC-4 F125: a cart showing free shipping checks out with free shipping.
- SC-5 E3: a returned line with a coupon gives back its price less its share of the discount.
