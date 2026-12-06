# FE-16 — Client favourites: no change needed (S-040)

**Affects:** Flutter client app (favourites screen, heart button) · **Change size:** none required · **Since:** S-040

URLs, request fields and response keys are unchanged (proven against recordings of the Laravel API).

| When | Behaviour (same as Laravel) |
|---|---|
| `POST …/products/{id}/fav` | The **route** id is the one toggled; a body `provider_product_detail_id` is ignored |
| Guest | Send `guest_token` on both the toggle and `favourites`; without it the guest sees no favourites |
| V2 toggle of an unverified or deleted product | 422 `{status: fail, message: "Product not available"}` |
| V1 list | Still shows favourites of unverified products; V2 hides them |
