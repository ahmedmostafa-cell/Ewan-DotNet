# FE-53 — Seed data: order limit on catalogue variants, rating titles from the stars (G-07)

Answers front-end ticket C17 (front-end reply of 2026-12-14). Seed data only; no API or response shape changes.

After a fresh `reset` (either catalogue, any scale or seed):
- every `product_variants.limit_num` is **5**, the value the store listing variants already had (pending revisions
  included), so a seeded product saves from the provider form without typing the order limit, and the admin's
  current-variants table shows 5;
- every seeded rating's title follows its stars: **5 → Excellent «ممتاز», 4 → Good «جيد», 3 → Poor «سيئ»**.

Everything else the seeder writes (ids, prices, image paths, the stars themselves) is unchanged, so
`tools/Ewan.Seeder/catalogs/building/images.csv` still matches `reset --catalog building` (scale small, seed 42).
Re-run `reset` to pick the change up; an existing database is not migrated.
