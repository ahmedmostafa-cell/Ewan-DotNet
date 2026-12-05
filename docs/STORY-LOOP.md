# The Story Loop — Ewan .NET backend

**This file is the authority for running Spec Kit stories unattended in this repository.** The `story-loop` skill points here. Adapted from Senux's loop to the Ewan migration design; where they differ, this file wins.

> **To start it:** *"Follow `docs/STORY-LOOP.md` and run S-0NN, then keep going."* — or `/story-loop S-0NN`.

---

## 0. The cycle

```
speckit-run <STORY>    ground-check → specify → clarify → plan → tasks → analyze (apply ALL)
      ↓
implement              code · tests · goldens · red-first demos
      ↓
deep-review <STORY>    adversarial pass → specs/<folder>/deep-review.md
      ↓
speckit-fix <STORY>    apply ALL findings → build → scoped tests ×2 → commit → push → PR
      ↓
merge · checkout main · pull  →  next story
```

Finishing a story is not finishing the task. Stop only for a genuinely blocking ambiguity, a red build you cannot fix, an escalation that needs the owner (design §4 E1–E9 or a needed consumer change), or an explicit instruction.

## 1. Standing instructions

| | |
|---|---|
| **Docker** | **Required for tests** (Testcontainers MySQL/Redis, design D17) and for the Laravel golden recorder (S-003). Start Docker Desktop if it is down. The docker *smoke* environment is not used. |
| **Tests** | Feature-scoped filters per story (`quickstart.md` §1) for the inner loop; before shipping also run the contract tests of every story already merged (cheap, catches regressions in Compat). |
| **graphify** | Not used. |
| **Clarify questions** | Answer with your own recommendation, record it as a decision with its reasoning, and continue — **except** anything touching the consumer contract, the schema rule, money/business outcomes (escalations) or production switching: those stop the loop and go to the owner. |
| **Between stories** | Merge, `git checkout main`, `git pull`, start the next. |
| **Production** | Work is local (rev 4); the loop never deploys and never touches the Railway server or its database. |

## 2. Where the work is defined

| | |
|---|---|
| **Rev 4 (2026-12-04)** | `docs/superpowers/specs/2026-12-04-ewan-rev4-direction-change.md` supersedes the remaining S-0NN order: Phase R (R-01…R-05), then Phase P route ports, then Phase F features. R/P/F story folders are `specs/<L><NN>-<slug>` (e.g. `specs/R01-new-schema`); S-0NN folders keep `specs/0NN-<slug>`. |
| **Which story is next** | §6.1 build-order table of `docs/superpowers/specs/2026-12-04-ewan-dotnet-backend-design.md` (S-001 … S-056 port; S-057 … S-066 client features, Phase 6, start only after its gate). Its decisions D1–D28 bind every story and are not reopened. Recount what has merged from `git log main`, never from CLAUDE.md. |
| **Which routes a story owns** | `docs/dotnet-migration/route-story-manifest.md` (generated; do not hand-edit — regenerate with `docs/dotnet-migration/tools/route_story_manifest.py`). |
| **What a route must do** | 🔴 **The Laravel source is the prototype** (`AppGenesis-EG/Ewan-Laravel`, `origin/release`; local `D:\Ewan-Laravel\Ewan-Laravel`), read with the analysis reports (`docs/dotnet-migration/analysis/02-04` backend, `07-09` consumers, `10` reconciliation). Where a report and the code disagree, the code wins — record the correction. |
| **Per-story artifacts** | `specs/<number>-<slug>/` — `spec.md`, `plan.md`, `quickstart.md`, `tasks.md`, `analysis.md`, `verification-record.md`, `deep-review.md`, `evidence/red/` |
| **Frontend handoff** | `frontend-handoff/FE-<n>-<slug>.md` (design D21) — measure the highest number in use. |

## 3. Ground-check

1. Read every Laravel file behind the story's routes: route file lines, controller method, FormRequest, Resource (and nested resources), model accessors/casts/observers, traits/helpers. Note every branch.
2. Read the consumer side for those routes (Flutter / Vue call sites, fields read, types expected).
3. Scan this repo: exists-vs-missing table; classify greenfield / hybrid / extend-only.
4. Measure, don't assume: every count and "doesn't exist" has a command behind it.
5. **Traceability** (`docs/traceability/README.md`): add one `branch:` row per reachable Laravel branch behind the story's routes to `docs/traceability/matrix.json`; every row the story owns must end with resolving evidence (golden or test). When shipping, append the story to `tests/Ewan.ContractTests/active-stories.txt` — that activates its goldens and the route-table gate for its routes.

## 4. Implementing

```bash
dotnet build Ewan.sln --no-incremental     # mandatory; compare warning count + new sites against baseline
dotnet test --solution Ewan.sln --no-build --filter-trait "Category=S0NN" --ignore-exit-code 8   # MTP runner; exit 8 = a project matched zero tests
```

- **Goldens first** for route stories: record Laravel's behaviour (S-003 harness) before writing the handler; the handler is done when the goldens pass.
- **Unit** for pure logic (100% line + branch gate on Domain/Application/API.Compat) · **integration** on Testcontainers MySQL with the D28 session contract · **contract** goldens · **structural fences** for properties no behavioural test catches (route table = manifest ∪ approved additions; no DDL; no unregistered raw SQL; no AutoMapper; no secrets).
- **Red-first demos** (`quickstart.md` §3): mutate shipped source, build `--no-incremental`, run, save output under `specs/<folder>/evidence/red/`, restore, **touch the restored file**, rebuild. Confirm green unmutated before counting red.
- **Schema (rev 4, 2026-12-04):** design D3 "database-first, no migrations" applied to the Laravel schema and is retired
  with it. The **new** schema (`docs/design/R-01-schema-design.md`) is EF Core code-first: every model change ships a
  migration in `src/Ewan.Infrastructure/Data/Migrations` (generated by `dotnet ef migrations add … --context AppDbContext`),
  and you **read the generated SQL** (`dotnet ef migrations script`) before committing. The R-01 test
  `Migrations_apply_cleanly_and_match_the_model` fails on any model change without a migration.
- **Expected deltas**: every intentional difference from Laravel is an entry in `tests/Ewan.ContractTests/deltas/` citing its design §4 item. Never edit a recorded Laravel golden.

### Test database
One MySQL container per test run (`Ewan.Golden.SharedMySql`), removed by the Testcontainers resource reaper — never disable Ryuk. Seeds: `full` (+ overlays `sms-on`, `shipping-city`, `no-commission`, `verification-email`), `minimal`.
Each test class is one isolated scenario; Respawn reset + Redis/files/fakes cleared per class; classes sharing a container are serialised (design D17). Diff failing test sets **by name** against a baseline taken on untouched code.

## 5. House rules

- **One declaration.** A rule, format or formula is declared once and called (Compat especially).
- **Reproduce, don't improve.** If Laravel does something odd that a consumer can observe, reproduce it and point at the evidence; improvements go through §4 of the design.
- **Laravel's SQL shape where runtimes share writes** (design §6.2): atomic increment where Laravel increments, assignment where it assigns, same commit points.
- **Gate-comment trap.** A grep fence is defeated by a comment naming the forbidden thing — reword the comment, never the fence.
- **Capture "before" values before mutating; verify from a fresh context.**

## 6. When a prediction turns out wrong

Correct it in place, name the measurement, keep the artifact honest. If an analysis report was wrong, add a correction note to the story's `verification-record.md` and to the report.

## 7. Shipping

```bash
git add -A && git commit        # body explains WHY; ends with the attribution footer
git push origin <branch>        # and new-origin once AppGenesis-EG/Ewan-DotNet exists
gh pr create -R ahmedmostafa-cell/Ewan-DotNet --base main --head <branch> ...
gh pr merge <N> -R ahmedmostafa-cell/Ewan-DotNet --merge --delete-branch=false
git checkout main && git pull origin main
```

Never push or open a PR while the build is red or the scoped filter has a new failure. Per story also write the **verification record** (baselines, gates with commands, red demos, failing-set name-diff, deviations, SC-coverage map, golden/traceability coverage).

## 8. Reporting

Once per story, briefly: what shipped, what was measured, what was found, PR link. Then start the next story.
