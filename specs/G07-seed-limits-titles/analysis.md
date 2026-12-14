# Analysis: G-07

| Check | Result |
|---|---|
| Sites | Every `new ProductVariant` in `src/Ewan.Infrastructure/Seeding` (3: building, default, revisions) and every `LimitNum = 5` (2 listing sites); the one ratings loop |
| Consumer | Provider product form (requires `limit_num`), admin current-variants table, provider/admin rating screens (title) |
| Spec ↔ plan ↔ tasks | FR-1 → T002; FR-2 → T003; FR-3 → T004; FR-4 → T007 |
| One declaration | `OrderLimit` replaces the two literals and serves the three new sites; the title rule is `TitleFor` |
| Contract | seed values only; no route or shape change |

## Findings applied
- **F1 (high, applied):** dropping the random title draw would shift every later random value (stars, emoji, notifications) and could break `images.csv` and the R02 reproducibility facts. The draw is kept and discarded (decision 3); R02 stays green unchanged.
- **F2 (medium, applied):** the ticket names two sites; the pending revisions are a third `ProductVariant` site with the same gap — covered (the G07 fact counts every variant, revisions included).
- **F3 (low, applied):** the building catalogue's titles could differ in count; the index is clamped to the list.

No CRITICAL/HIGH findings open.
