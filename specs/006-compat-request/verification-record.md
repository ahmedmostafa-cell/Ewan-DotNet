# Verification Record — S-006
Date 2026-12-04 · Branch `006-compat-request`.
- Laravel ground truth: `request-parity.expected.json` from PHP 8.2.31 / Laravel 8.83.29 (23 cases incl. `_method` in JSON honoured, PHP name mangling, out-of-order/sparse indexes, trim exemptions, empty→null in JSON and query, invalid override rejected). Re-recorded type-exact (floats tagged).
- nginx 413 golden recorded from the production image: `text/html`, nginx page with `nginx/1.30.8` footer; replays identically on .NET.
- **Bug found by the coverage gate**: `cond ? long : double` widened every JSON integer to a double; the first parity comparison (numeric equality) could not see it. Fixed (`(object)` arms), parity made type-exact, regression demo RD-7.
- Gates: build 0 warnings · **227/227** · coverage gate PASS (118 classes) · format clean.
- Red demos: RD-1 dot mangling · RD-2 last-wins · RD-3 password trim · RD-4 body `_method` · RD-5 multipart on PUT · RD-6 limit 30 MB vs golden · RD-7 integer widening — all RED.
