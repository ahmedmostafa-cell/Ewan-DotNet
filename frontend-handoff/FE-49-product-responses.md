# FE-49 — Product responses carry what the dashboards need (G-03: B6, B7, B8)

All three changes only add keys. Existing keys keep their names, values and order. The dashboard slider answers
(`products` of a slider) print the same list resource, so they carry the B6 and B7 keys as well.

## B6 — variant prices in the dashboard product resource
- Every `product_details[]` entry of the dashboard product answers (`GET /api/{v2/}dashboard/products`,
  `GET /api/{v2/}dashboard/products/{id}`, `products_without_paginate`, `category/{id}/products`, and the store/update
  answers) now has, right after `limit_num`:
  - `price`: number, the catalogue variant's price (e.g. `50.5`);
  - `offer_price`: number, or `null` when the variant has no offer.
- These are the catalogue variant's figures, the ones the update below writes. A store's listing price is a separate
  figure and is not part of this resource.
- **Editing a variant's price:** `PUT` or `PATCH /api/v2/dashboard/products/{id}` (V1: `/api/dashboard/products/{id}`), with
  `provider_id` (required by the product form, as today) and, for each variant to change:
  - `product_details[i][product_detail_id]`: the variant `id` from `product_details[]`;
  - `product_details[i][price]`, `product_details[i][offer_price]`.

  JSON body example: `{"provider_id": 12, "product_details": [{"product_detail_id": 345, "price": 60, "offer_price": 45}]}`.
  A detail without `product_detail_id` adds a new variant. The answer is the updated product with the new `price` /
  `offer_price`.

## B7 — `size_guide_id`
- The dashboard product resource (show, store/update answers) and the list resource (`products`, `products_without_paginate`,
  `category/{id}/products`) now have `size_guide_id` right after `size_guide`: the id of the size guide image, or `null`
  when the product has none (then `size_guide` is `null` too).
- **Removing the size guide:** `DELETE /api/v2/dashboard/products/images/{size_guide_id}` (V1:
  `/api/dashboard/products/images/{size_guide_id}`), the same route as for any product image. Afterwards `size_guide`
  and `size_guide_id` are `null`. Uploading a new `size_guide` file on update still replaces the old one.

## B8 — `data.verification_status` on the provider's own-product save
- `POST /api/v2/provider/own_products` and `PUT`/`PATCH /api/v2/provider/own_products/{id}` answers now have
  `data.verification_status`: the status of the product the answer describes:
  - store → `pending`;
  - update that changes a verified product → `data` is the new revision (`verification_required: true`) → `pending`;
  - update applied in place → the saved product's status (`verified` when nothing tracked changed on a verified product,
    `pending` for a pending or previously rejected product).
- Use it to redirect (e.g. to the pending tab) without a second request. The V1 routes (`/api/provider/own_products`)
  are unchanged.
