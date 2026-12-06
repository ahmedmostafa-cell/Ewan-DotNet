# Analysis: S-036
| ID | Severity | Finding | Resolution |
|---|---|---|---|
| A1 | HIGH | `sort` reaches `orderBy` unvalidated. | Decision 2; red R2. |
| A2 | HIGH | Updates with an existing detail always fail (unknown column). | Decision 5; red R3. |
| A3 | HIGH | `image_id` replaces another product's image. | Decision 5 (404). |
| A4 | MEDIUM | Ungrouped keyword widens the filters. | Decision 1; red R1. |
| A5 | MEDIUM | Provider store writes the user phone to the store; update nulls the phone code. | Decisions 7, 8; red R4, R5. |
| A6 | MEDIUM | Int feature entries crash every product resource. | Decision 4; goldens avoid seed products 1 and 4. |
| A7 | MEDIUM | The Vue admin uses `products.ordering`, which the .NET schema lacks. | Migration `ProductOrdering`. |
| A8 | LOW | `provider_products` keyword never matches; missing category / provider are 500s. | Decisions 3, 8, 9. |
| A9 | LOW | The recorder sends no files, so variant media and uploads are not in goldens. | Integration covers them. |
| A10 | LOW | Decision 1 cannot be shown red: each LINQ `Where` is ANDed, so the grouping is structural. | Covered by the list tests; red demos target decisions 3, 5, 7, 8, 9. |
