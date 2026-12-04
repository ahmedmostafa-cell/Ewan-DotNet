# Feature Specification: Traceability Matrix & Route-Table Gate (S-005)
**Branch**: `005-traceability` · **Created**: 2026-12-04 · **Input**: design §6.1 row 5, D23, §7 "traceability gate"; Codex R1-14.

## Context & ground-check
Golden files prove what they cover; nothing yet proves that *everything* Laravel does is covered. Exists: route manifest (362 routes, 39 story owners), harness + goldens (S-003), `active-stories.txt` (replay selection). Missing: matrix, checker, route-table gate, approved-additions file. **Scope**: greenfield.

## Requirements
- FR-001 `docs/traceability/matrix.json`: rows `route` (one per manifest route, owner = manifest story), `compat` (37 rules of analysis/10 §7, each with an owner story), `branch` (added per route story in its ground-check).
- FR-002 Generator `tools/traceability/sync_matrix.py` (idempotent; preserves evidence).
- FR-003 Checker: every manifest route has a row with the same owner; all 37 rules present; every row owned by a **delivered** story (`active-stories.txt`) has ≥1 evidence entry and every entry resolves (`golden:` scenario + golden exist; `test:` method exists).
- FR-004 Route-table gate (D23): routes of delivered stories are served by .NET with Laravel's verbs (HEAD excluded); .NET serves nothing outside Laravel's table ∪ `docs/architecture/approved-route-additions.md`; approved additions are not Laravel routes.
- FR-005 Process: STORY-LOOP ground-check adds `branch:` rows; shipping appends the story to `active-stories.txt`.

## Success criteria
SC-001 399 generated rows (362 + 37); regeneration idempotent. SC-002 Each failure mode red-demonstrated (missing row, missing evidence, unapproved route, delivered-but-unserved story).

## Assumptions
HEAD is not a consumer verb (none of the three consumers sends it); Laravel answers HEAD for GET routes — recorded, not gated.
