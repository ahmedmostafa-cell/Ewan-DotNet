# Analysis: R-01 (spec ↔ plan ↔ tasks ↔ design ↔ branch)

| ID | Severity | Finding | Resolution |
|---|---|---|---|
| A1 | HIGH | Design §7.3 maps the provider image to an owner file column; `Provider` had none (Laravel `Provider::image` reads `images/providers/…`). | Applied: `Provider.ImageFile`, migration regenerated (T005, T014). |
| A2 | HIGH | `docs/STORY-LOOP.md` §4 still says "No migrations, ever (design D3)"; contradicts rev 4 and this story. | Applied in T002. |
| A3 | MEDIUM | `story_id_pattern` maps `R-01` → `1` → `specs/001-*` (S-001's folder). | Applied in T002: R/P/F stories use `specs/<L><NN>-<slug>`; noted in `project.yml`. |
| A4 | MEDIUM | Design §3.6 lists vendor ledger types incl. "refund", §8.6 uses sale/commission reversals; the model comment follows §8.6 (later revision wins). | No change; §8.6 is authoritative. |
| A5 | LOW | §7.5 says `active_key`; §8.3 replaced it with `is_live`. Model follows §8.3. | No change. |
| A6 | LOW | §3.1 `permission_groups` / `user_roles` and §3.3 `product_change_requests` were dropped by §7.1/§7.4; none in the model. | No change (consistent). |

Coverage: every FR maps to tasks (FR-001 T011–T014; FR-002 T003–T010; FR-003/004 T016; FR-005/006/007 T011+T016;
FR-008 T013+T016; FR-009 T015). Every SC maps to a test or red demo (SC-007 → T018). No unmapped tasks.
