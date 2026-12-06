# FE-12 — Dashboard products and dashboard provider (S-036)

**Affects:** Vue admin dashboard (products, provider pages) · **Change size:** none required · **Since:** S-036

All URLs, request fields and response shapes are unchanged (proven against recordings of the Laravel API).

| When | Before (Laravel) | Now | What the admin sees |
|---|---|---|---|
| Products list with `keyword` plus other filters | The keyword's `OR` widened the other filters | The keyword narrows within the filters | Correct filtered results |
| `sort=<unknown column>` | **500** (raw column in SQL) | Sorted by id; `order` other than `asc` descends | The list loads |
| Filtering by a last-level `category_id` | Empty list | That category's products | Results for leaf categories |
| `category/{missing id}/products` | **500** | `[]` | An empty list |
| A product whose variant `features` holds plain ids | **500** on every list/show containing it | Each such entry prints `{feature:null, value:null, values:[]}` | The product opens |
| Updating an existing variant (`product_details[n][product_detail_id]`) | Always **422** | The variant is updated; its media `image_id` replaces that image | Variant edits save |
| A media `image_id` from another product | Replaced the other product's image | **404** | Nothing changes elsewhere |
| Updating with `product_details` but no `category_ids` | **500** | Saved | The edit works |
| `ordering` field | Not stored by the .NET schema before S-036 | Stored (nullable int) | The value persists |
| Provider store: the store's phone | The user phone was copied | `provider_phone` is stored | The phone typed for the store |
| Provider update without `country_id` | Phone code and country were cleared | Kept | Phone code stays |
| Provider update of a missing provider | **500** | **404** | The standard not-found error |
| `provider_products/{id}?keyword=` | Always empty | Filters by product name/description | Search works |

## What the dashboard needs to do
Nothing.
