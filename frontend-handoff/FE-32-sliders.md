# FE-32 — Dashboard sliders (S-021)

No request/response change for `src/views/company/sliders/` (`GET/POST slider`, `GET/PUT/DELETE slider/{id}`): the
.NET routes answer the same envelopes and resources as Laravel (golden-verified).

Notes for the Vue admin:
1. **Permission roots.** `index.vue`/`Form.vue` check `sliders.store` / `sliders.update` / `sliders.destroy`, while the
   backend permission keys are `slider.index|store|show|update|destroy` (unchanged from Laravel). Buttons gated on
   `sliders.*` stay hidden for roles granted only `slider.*` — align the FE checks to `slider.*`.
2. **V2 routes** (`POST /api/v2/dashboard/slider`, `PUT /api/v2/dashboard/slider/{id}`) refuse products that are not
   verified (422 `messages`). A provider slider (no `product_ids`) now saves instead of Laravel's 500. V2 update still
   validates with the store rules (names, both images and a free `ordering` required) — the Vue admin uses v1 only.
