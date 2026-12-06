# Analysis: S-037
| ID | Severity | Finding | Resolution |
|---|---|---|---|
| A1 | CRITICAL | V2 dashboard routes need only a token: any provider or client can create, edit or delete any product. | Decision 9 (V1 permissions); red R7. |
| A2 | HIGH | The merge leaves image files in the revision's folder: the original's images break. | Decision 8 (copy files); red R5. |
| A3 | HIGH | The merge re-points the original's listing variant at the revision's variant. | Decision 8; red R6. |
| A4 | MEDIUM | Several images of one option: only the last survives the merge. | Decision 8 (all are copied). |
| A5 | MEDIUM | `product_details` without `category_ids` is a 500 (V1 and V2). | Decision 3. |
| A6 | MEDIUM | V2 store/update listing pricing duplicates logic with fallbacks. | Decision 6: priced from the saved variant (same values). |
| A7 | LOW | The golden's `needs_verification` list mixes a revision and its original, which shape comparison cannot match. | Step narrowed to `verification_status=pending`. |
| A8 | LOW | Laravel seed products with int features 500 the category list. | Golden lists category 3. |
