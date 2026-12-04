# Verification Record — S-011
Date 2026-12-04 · Branch `011-storage-images`.
- Laravel facts recorded (origin/release helpers): extension from content (`.png` JPEG → `.jpg`); jpg/png/webp re-encoded, GIF byte-identical as `{uuid}___{original}`; svg/pdf through uploadImg throw (500); empty file → `application/x-empty`, hash name without extension; local-disk URLs use the request host, public-disk URLs `APP_URL/storage` (`//` with a trailing slash); multipart: files win over same-named fields, empty file names vanish, client paths reduced to basenames, oversize → error 1 / octet-stream / size 0, extra parts beyond max_file_uploads dropped, Arabic names kept.
- Cross-runtime run on a shared storage/app (bind mount, FILESYSTEM_DRIVER=public, php as www-data): **10/10**; Laravel's own modes dirs 755 / files 644 (www-data).
- Probe tooling note: `php -S` must be killed by pid on Windows (proc_terminate does not reach it) — fixed in the probe.
- Gates: 0 warnings · **1033/1033** · coverage gate PASS (161 classes) · format clean.
- Red demos RD-1…RD-6 all RED (client-name extension, GIF re-encoded, URL without verbatim APP_URL, empty names kept, input wins, NUL text).
