# Analysis: S-043
| ID | Severity | Finding | Resolution |
|---|---|---|---|
| A1 | CRITICAL | Multi-store checkout charges and notifies only the last order (E2). | Decisions 1–3 (R-01 §7.2, §8.2). |
| A2 | HIGH | A coupon is used and fully discounted once per provider order. | Decision 4 (R-01 §7.10). |
| A3 | HIGH | Card payments are not verified with Tap (E1). | Kept (decision 8): recorded `needs_review`; owner decision pending. |
| A4 | HIGH | Stock check and decrement are not atomic (overselling). | Decision 7. |
| A5 | MEDIUM | The wallet pre-check ignores shipping (negative balances). | Decision 2. |
| A6 | MEDIUM | City shipping 500s for non-shipping cities; multiplied per order by the store count. | Decision 6. |
| A7 | MEDIUM | Free-shipping threshold shown in the cart is not applied at checkout. | Kept; escalation E-43a. |
| A8 | LOW | Only the first store is checked for open/available. | Decision 5. |
| A9 | LOW | Laravel's response to a multi-store checkout cannot be recorded as parity. | Golden covers single-store; integration tests cover multi-store. |
