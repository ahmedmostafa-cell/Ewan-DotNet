# Verification Record — S-008
Date 2026-12-04 · Branch `008-compat-errors`.
- Laravel truth: goldens recorded from origin/release (all goldens re-recorded after adding CORS/Vary to the compared headers); validation messages recorded by the booted app (PHP 8.2.31 / Laravel 8.83.29), 405 cases incl. ar/en/unknown locale.
- Findings recorded from Laravel (not assumed): invalid `_method` → `404 {"message":"Bad hostname provided."}` (not the Arabic body); `/API/...` gets no CORS header; plain OPTIONS → 200 `text/html` + Vary; `required_if` against an array field crashes Laravel (500) — reproduced as an exception; `en` attribute names are Arabic copies; unknown rules render their key.
- Harness: canonical JSON newline pinned to `\n` (deltas holding JSON are platform-independent).
- Gates: 0 warnings · **821/821** · coverage gate PASS (142 classes) · format clean.
- Red demos: RD-1 429 kept · RD-2 no ACAO · RD-3 case-insensitive · RD-4 implicit attribute snake · RD-5 Integer not numeric · RD-6 Arabic body for bad override · RD-7 en default — all RED.
