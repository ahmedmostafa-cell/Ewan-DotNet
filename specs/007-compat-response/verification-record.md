# Verification Record — S-007
Date 2026-12-04 · Branch `007-compat-response`.
- Ground truth recorded by booting the Ewan-Laravel app (PHP 8.2.31, Laravel 8.83.29, Carbon 2.73.0, tz Asia/Riyadh).
- Corrections found by measurement (not shipped wrong): (1) first `UrlWindow` port used window = 2×onEachSide — recorded pages showed window = onEachSide+4 → fixed from the framework source; (2) calendar cases first recorded with an explicit comparison date produced Carbon's "before/after" wording — re-recorded relative to now as Ewan calls it; (3) day-borrowing diff disagreed on Jan 31 → Mar 1 — replaced by PHP overflow month arithmetic, which matches every case.
- Gates: 0 warnings · **335/335** · coverage gate PASS (123 classes) · format clean.
- Red demos: RD-1 `/` unescaped · RD-2 whole floats `.0` · RD-3 sparse maps as lists · RD-4 window 2 · RD-5 clamped months · RD-6 Arabic 11+ plural — all RED.
