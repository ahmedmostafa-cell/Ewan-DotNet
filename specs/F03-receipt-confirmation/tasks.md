# Tasks: F-03 — receipt confirmation

- [x] T001 Ground check (spec table): fields exist (receipt_code, receipt_confirmed_at, delivered_at); provider path refuses agent orders; timeline client-only.
- [x] T002 `OrderDelivery`: shared vendor-earnings recorder; the provider's delivered path uses it (no behaviour change).
- [x] T003 `ReceiptHandlers`: `ConfirmReceipt` (decisions 1–3) and `MarkOrderDelivered` (decision 4), one conditional update + history + earnings in a transaction.
- [x] T004 Client route `confirm_receipt` + store notification on change; dashboard route `mark_delivered`.
- [x] T005 Client order resource keys (decision 5); timeline of every actor (decision 6).
- [x] T006 Lang en/ar: messages + `receipt_confirmed` notification texts.
- [x] T007 Catalog addition (`mark_delivered` → `orders.assign_delivery`), approved routes, active stories, unit catalog count 11.
- [x] T008 `ReceiptConfirmationTests` (Category F03, 4 tests).
- [x] T009 Golden deltas for the resource keys and timeline (`deltas/F-03.json`).
- [x] T010 Red demos (money and permission): R1 wrong code accepted, R2 repeat writes earnings twice, R3 accountant may override, R4 timeline client-only.
- [x] T011 Register (F222, E8, DEC-F03, FE-41), matrix rows, FE-41 handoff.
- [x] T012 Pre-push: unit project, format, F03 + affected integration suites, full contract replay.
