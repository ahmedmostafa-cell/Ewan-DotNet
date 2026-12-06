# FE-10 — Provider products: clothes catalogue, protected deletes (S-034)

**Affects:** Flutter provider app (catalogue, "my products", product images) · **Change size:** none required · **Since:** S-034

All URLs, request fields and response shapes are unchanged (proven against recordings of the Laravel API).

| When | Before (Laravel) | Now | What the provider sees |
|---|---|---|---|
| Opening `category/{id}/products` for a category whose main category has **both colours and sizes** (clothes) | **500** on every request (a malformed SQL join) | **200** with the usual paginated product list; `color_ids`, `size_ids` and `features` (value ids) filter it; newest first, `sorted=recommended` shuffles | The clothes catalogue works. |
| Deleting a product (`products/{id}`) or a priced variant (`product_detail/{id}`) that was **already ordered or rated** | Deleted; the ratings were erased and the order lines lost their link | Refused: **422** `{"status":"fail","data":null,"message":"<the data was not saved, try again>"}` | The existing error message; the product stays. Deactivating it (`is_active=0` on update) hides it. |
| Deleting an image (`products/images/{id}`) of a product the provider **does not own** (a catalogue product) | Deleted, for every provider | **404** like any unknown image | Nothing changes for the provider's own products. |
| Saving a priced variant without `product_detail_id` | Stored without a variant | 422 `fail` (Laravel's failure envelope) | Every catalogue product sells through a variant. |

## What the app needs to do
Nothing.
