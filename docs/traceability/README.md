# Traceability matrix (S-005)

`matrix.json` maps everything Laravel does to an owning story and to evidence. CI (`Ewan.ContractTests.Traceability`)
fails when:
- a manifest route has no row, or rows and manifest disagree on the owner (`python tools/traceability/sync_matrix.py` regenerates route and compat rows and never deletes evidence);
- a row owned by a **delivered** story (listed in `tests/Ewan.ContractTests/active-stories.txt`) has no evidence, or evidence that does not resolve;
- .NET serves a route of a delivered story with different verbs, or any route outside Laravel's table and `docs/architecture/approved-route-additions.md` (route-table gate, design D23).

Row kinds:
- `route` — one per Laravel route (generated).
- `compat` — the 37 rules of analysis/10 §7 (generated).
- `branch` — added by each route story during its ground-check: one row per reachable branch of the Laravel code behind its routes (validation outcome, condition, observer, resource conditional, side effect), `id: "branch:S-0NN:<short-name>"`, `source: "<file>:<line>"`.

Evidence formats: `golden:<story>/<route-folder>/<scenario>` (scenario + golden must exist) · `test:<Class>.<Method>`.

A story is delivered when it appends itself to `active-stories.txt` — which also activates replay of its goldens.

## Limits (stated on purpose)
- **Evidence is existence-checked by CI** (the golden/test exists and the suite is green). Whether a test actually asserts its row is checked in each story's deep-review.
- **Per-endpoint compat rules** (R19 status codes, R28 enum strings, R29 typo'd keys, R36 known 500s) are proven *per route* by that route's rows and goldens; the compat row's evidence proves only the shared mechanism.
