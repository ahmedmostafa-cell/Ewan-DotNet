# Verification Record — S-014
Date 2026-12-04 · Branch `014-write-primitives`.
- Recorded from origin/release@9be73a5 (php as www-data): 11 cases — merge into existing/new/stock-capped/unknown-guest carts, favourites, phone-code cascade, stock increment, checkout stock assign, coupon usage, wallet charge (existing/new wallet).
- .NET: 11/11 match statement text/order and row effects. Harness finding fixed: replay AUTO_INCREMENT now reseeded (Respawn `WithReseed`).
- Gates: 0 warnings · **1056/1056** · coverage gate PASS (163 classes) · format clean.
- Red demos RD-1…RD-5 all RED (no stock cap, atomic decrement, cascade without providers, duplicate favourite kept, no reseed).
