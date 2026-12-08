# FE-29 — Dashboard statistics, provider home, provider reject reasons (S-053)

Routes unchanged: `GET dashboard/statistics`, `GET provider/home`, `GET provider/reject_reasons` (`type`). Shapes and messages unchanged.

Nothing changes for the apps. Behaviour kept from Laravel that the panels may want to know about:
1. Each statistics row's `id` is random on every call (Laravel's `rand(0, 999)`); do not use it as a key.
2. "Daily earnings" is practically always empty: Laravel compares the order time with the current second. If the owner asks for "today", only the number changes.
3. The provider home `products.count` can be negative (listed variants less the images shown).
4. `dashboard/statistics` stays staff-only (R-03); a client or provider token gets 403.
