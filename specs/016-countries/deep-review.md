# Deep Review: S-016 Countries

> **SELF-REVIEW** (loop approach A). Design reviewed by Codex (gpt-6-astra, read-only): CHANGES REQUIRED ×2 → SIGN-OFF
> in round 3 (plan.md "Codex review").

## A. Verdict
**PASS** — findings fixed on the branch.

## B. Findings
Issue 1: [HIGH] Exact replay of the recorded validation golden showed Laravel puts wildcard-expanded attributes
(`area.0.lat`) **after** all explicit ones (`ValidationRuleParser::explode` appends them) — **fixed** in the evaluator;
unit test added; the validation golden now matches byte for byte.
Issue 2: [HIGH] R-02 seeder stored phone codes as `+966`/`+20` while Laravel stores `966`/`20` (the apps display and
compare `phone_code`) — **fixed** (FR-010); `show_phone_code` carries the `+`; nationalities/continents added.
Issue 3: [MEDIUM] The full parallel suite pushed the R-02 "small seed < 60 s" budget over the limit once a second
seeded fixture was added — **fixed**: classes that seed a whole database share one serial collection.
Issue 4: [MEDIUM] App-list test depended on test order (other tests add newer countries) — **fixed** (filters the two
seeded countries).
Issue 5: [MEDIUM] Defensive branches with no reachable input (unknown rule after parsing, non-dictionary area) —
**removed**; remaining edge paths (unclassified DB error rethrown, post-commit delete failure logged, explicit nulls,
falsy phone code, malformed area points) have tests.
Issue 6: [LOW] `dashboard/api.update.fail` has no translation file in Laravel, so its body carries the key itself —
kept (parity) and documented in FE-3.

## C. Coverage validation
✓ spec FR-001…FR-011 · ✓ tasks T001–T013 · ✓ constitution (migrations untouched; Compat reused; one feature folder)

## D. Drift
| Intended | Actual | Verdict |
|---|---|---|
| one folder per route (D6) | `Features/Countries/{CountryQueries,CountryCommands}.cs` — the three identical `latest()->get()` routes share one query | accepted: same Laravel query, one handler |
| goldens for store success | store needs a file upload the scenario format cannot send → covered by behaviour tests; update success + store validation are goldens | accepted |

## F. Risks
Delete refusals and cascade refusals are new 422s (FE-3). Keyword search does not escape `%`/`_` (same as Laravel).

## IMPLEMENTATION FIX TASK
Story: S-016
Fix the following issues: (none — all findings fixed on the branch)
