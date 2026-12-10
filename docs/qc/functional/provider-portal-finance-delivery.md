# Functional Tests — Provider Portal: Courier orders, Own withdrawals, Decision notices (Vue Provider)

## Story objective

A store (provider) prepares orders; when Ewan's courier carries an order, the **client** confirms delivery (or staff
mark it delivered) — the store can no longer set such an order to Delivered itself. The store asks Ewan to pay out its
wallet and must see its own requests and the decision on each. Stories F-03 and F-05.

**Status today** (`feature/ui-unified-shell` cb2093a): order actions are built; the own-withdrawals list and the
withdrawal / client-confirmed notification types are not (FE-43, FE-38; `frontend-handoff/FE-47-consolidated.md`).

> **Accounts:** `provider1@ewan.test` … (demo password, README). Tags as in the other files.

---

## A. Orders carried by a courier (F-03)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| PP3-003 | [built] Store moves a courier order up to In the way | Order assigned to a courier (AD8-014): Accept → Preparing → Exit from the store → In the way. | Each step succeeds as for any order. (Exit from the store has no buttons today — F219, FE-47.) | ☐ |
| PP3-004 | [partial] Store cannot set Delivered on a courier order | On that In-the-way order choose "Delivered". | **Intended:** a clear refusal ("the client confirms delivery"). **Actual:** the server refuses as not found and the portal shows "saved, but the server reported an error" (F220 pattern, FE-47). Status stays In the way. | ☐ |
| PP3-005 | [partial] Client-confirmed notice | Client confirms receipt (CA4-001). | The bell shows "the client … confirmed receiving the order …". **Actual:** it shows under "Management" with no link (F205, FE-47). | ☐ |
| PP3-006 | [built] Orders without a courier unchanged | An order without a courier: In the way → Delivered. | Delivered as before. | ☐ |

## B. Own withdrawal requests (F-05, FE-43)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| PP3-001 | [built] Request a withdrawal | Wallet → Withdraw → amount within the balance → Send. | Success message; staff get a notification (AD8-041). | ☐ |
| PP3-002 | [gap] Decision notice | Staff accept / reject it (AD8-042). | Notification accepted / rejected: reason, opening the requests list. **Actual:** arrives as "Management" without a link (FE-43). | ☐ |
| PP3-007 | [gap] My withdrawal requests | Wallet → "My withdrawal requests". **Check today:** `GET /api/provider/withdrawals`. | Own requests only, newest first, 10 a page, with status and reason. | ☐ |

## Known limitations (report, don't pass)

- **F205, F219, F220, FE-43** — notification types, the Exit-from-the-store buttons, the stale-action message and the
  requests list are front-end work in FE-47; not new findings.

## Traceability

| Feature / endpoint (METHOD path) | Story | Case IDs | Status |
|---|---|---|---|
| POST /api/provider/change_status/{order_id} — delivered refused with a courier | F-03 (S-045 decision 2) | PP3-003, PP3-004, PP3-006 | PARTIAL (F220) |
| Provider notice `notify_type: client`, status delivered (client confirmed) | F-03 | PP3-005 | PARTIAL (F205) |
| POST /api/provider/withdrawals → staff notice | F-05 | PP3-001 | COVERED |
| GET /api/provider/withdrawals; decision notice | F-05 | PP3-002, PP3-007 | GAP (FE-43) |
