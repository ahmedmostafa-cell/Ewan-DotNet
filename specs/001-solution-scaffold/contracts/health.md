# Contract: Health endpoint

The only HTTP contract S-001 exposes. Reproduces Laravel production's nginx health response (`Ewan-Laravel origin/release:docker/nginx.conf.template`).

| | |
|---|---|
| Request | `GET /health` (no auth, no headers required; `HEAD` behaviour not asserted in S-001) |
| Status | `200` |
| `Content-Type` | `.NET`: `text/plain` (no charset). **Correction (S-003 recording):** Laravel's nginx actually sends two Content-Type values, `application/octet-stream, text/plain` (`default_type` + `add_header`). Only Railway's health check calls `/health`; the difference is a registered delta (`tests/Ewan.ContractTests/deltas/S-003.json`). |
| Body | `ok` (2 bytes, no trailing newline) |

Any other path on the API host in S-001: no business handler; status `404`. The Laravel-compatible 404 JSON body is S-008's scope and is **not** asserted here.

Gateway host in S-001: no routes; not part of any consumer contract yet.
