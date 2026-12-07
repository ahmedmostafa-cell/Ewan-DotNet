# FE-24 — Ratings (S-048)

Routes unchanged: `GET /api/client/rates/{provider_product_detail_id}`, `POST /api/client/rates`, `GET /api/client/rates/show/{rate_id}`, `GET /api/client/my_rates`, `GET /api/provider/my_rates`, `GET /api/dashboard/rates`, `GET|DELETE /api/dashboard/rates/{rate}`. Shapes, permissions (`rates.index|show|destroy`) and messages unchanged.
Checked against `feature/ui-unified-shell`: Ewan-Vue-Admin `views/company/rates/index.vue` (list with `from_date`/`to_date`/`page`, delete) reads the same fields. The provider panel has no ratings screen.

What changes:
1. **Mobile app (client):** rating an order that is not the user's, or a product that is not a line of that order, answers 422 (`errors.order_id` / `errors.provider_product_detail_id`, Laravel's "selected … is invalid" message).
2. Rating the same product of the same order again **replaces** the earlier rating (same `id` in the answer; new images replace the old ones) instead of adding another.
3. Half stars (e.g. `4.5`) count in the product's average; `rate` is still printed as an integer.
4. `emoji` is a string (`"3"`), as Laravel always returned it — also in the product-details reviews.
5. Deleting a rating in the dashboard updates the product's average.
