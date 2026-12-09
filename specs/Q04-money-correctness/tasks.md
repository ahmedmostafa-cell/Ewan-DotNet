# Tasks: Q-04

- [x] T001 Ground-check: Laravel (`OrderController@isPayment`, wallet `charge` ×2, `ChargeRequest`, `Traits/Cart.php`, `Traits/OrderOperation.php`, `ReturnOrderController`), .NET sites (`CheckoutHandlers`, `WalletHandlers`, `CartHandlers`, `ReturnHandlers`, `OrderMoney`), Flutter `release` (goSell service, card checkout and order screen, wallet top-up and bloc) and the goSell SDK result keys
- [x] T002 Tap client: `ITapGateway`/`TapLookup`/`TapVerifier` (Application), `TapOptions`/`TapGateway` (Infrastructure), configuration wiring
- [x] T003 `is_payment` verification and amount scope (F114/E1); top-up verification (F114/E1)
- [x] T004 `charge/check` route + approved additions; out-of-limit money kept (F129)
- [x] T005 One free-shipping rule for cart and checkout (F125)
- [x] T006 Return credit formula (E3)
- [x] T007 Unit tests (money math, Tap client with a fake handler); integration Q04 facts; S-047 coupon fact updated
- [x] T008 Config slot (compose, `.env.example`), runbook (BA-04)
- [x] T009 Replay S-003/S-005; `deltas/Q-04.json`
- [x] T010 Red-first demos R1–R5
- [x] T011 Traceability rows, FE-36, open-points register, analysis, deep review, verification record
