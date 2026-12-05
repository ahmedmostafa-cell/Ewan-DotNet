# Deep Review: S-023 Colors & Sizes

> **SELF-REVIEW** (loop approach A).

## A. Verdict
**PASS** — findings fixed on the branch.

## B. Findings
Issue 1: [HIGH] Recording a successful create showed Laravel answers **201** for a model created in the request
(`JsonResource` + `wasRecentlyCreated`) unless the controller reloads it with `fresh()`. Already-merged S-016 (countries),
S-019 (content) and S-022 (categories) answered 200 — **fixed** here with tests; cities/districts use `fresh()` → 200
(correct). FE-6 records it.
Issue 2: [HIGH] Missing columns (`colors.ordering`, `sizes.ordering`, size `tag`/`desc`) — additive migration
`ColorSizeFields` (generated SQL read; ordering defaults to 0 = Laravel's `(int) null`); S-022's features bundle now
prints the real values.
Issue 3: [MEDIUM] Our stored 0 ordering stands for Laravel's NULL, which never equals anything — the uniqueness check
treats 0 as always unique (a non-numeric ordering reads as 0 in MySQL); tested for colors and sizes.
Issue 4: [MEDIUM] Color-name uniqueness spans both locales (`unique:color_translations,name,{id},color_id`) — test
strengthened after red demo Z1 stayed green (the clash now exists only in Arabic).
Issue 5: [MEDIUM] In-use color/size delete refused (product variants); a size's category links go with it, and a refused
delete rolls back (links kept).
Issue 6: [LOW] Evaluator gained `required_without` (implicit) and `distinct` (loose PHP comparison); `required` reuses the
same presence check.

## IMPLEMENTATION FIX TASK
Story: S-023
Fix the following issues: (none — all findings fixed on the branch)
