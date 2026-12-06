# FE-11 — Provider own products: scoped edits, offers, revisions (S-035)

**Affects:** Flutter provider app ("my products", V1 and V2 own_products) · **Change size:** none required · **Since:** S-035

All URLs, request fields and response shapes are unchanged (proven against recordings of the Laravel API).

| When | Before (Laravel) | Now | What the provider sees |
|---|---|---|---|
| Searching own products by `keyword` | Other providers' products whose name matched also appeared | Only the provider's own products | Correct search results |
| Updating or deleting a product the provider does not own | Allowed | **404** | Nothing changes for their own products |
| Updating with `offer_price` | Always failed (V1 **500**, V2 **422**) | Saved; the listing shows the offer and its percentage | Offers can be edited |
| V1 update of a **verified** product | Changed it live, with no review | Sent for review like V2: a pending revision; V1's answer shape and message are kept (`data` is the revision) | The change appears after admin approval, as in V2 |
| V1 update failing (e.g. a null price) | 500 (an exception dump) | 422 `{"status":"fail","data":null,"messages":…}` like V2 | The existing error message |
| Sorting by `most_popular` / `least_popular` | **500** always | Products ordered by their order lines (never-ordered ones are not listed) | The sorts work |
| Deleting a product that was already ordered | Its listing (with history) was deleted | The product is deleted; its ordered listing is kept, inactive | Same success answer |
| Changing `code` (V2) | Ignored, even after approval | Applied (in place, or in the revision) | The new code |

## What the app needs to do
Nothing.
