# Analysis: S-042
| ID | Severity | Finding | Resolution |
|---|---|---|---|
| A1 | HIGH | The client list compares `max_used_num` with a string: used-up coupons stay listed. | Decision 4; red R1. |
| A2 | HIGH | Deleting a redeemed coupon would orphan checkout history. | Decision 6; red R2. |
| A3 | MEDIUM | Store with an image, or with null `is_active` / `num_of_used`, answers 500. | Decisions 2 and 5; tests. |
| A4 | MEDIUM | Our limit columns were NOT NULL, Laravel's nullable. | Decision 1; migration. |
| A5 | LOW | Targeting (`apply_coupon_on`) is forced to `all`; the resource's lists are always empty. | Kept (decision 7). |
| A6 | LOW | The per-user limit was counted over orders. | Decision 8; red R3. |
| A7 | LOW | `check_coupon` and the cart print different shipping prices. | Kept (decision 9); red R4. |
