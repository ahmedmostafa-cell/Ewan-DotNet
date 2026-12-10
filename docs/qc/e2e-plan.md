# End-to-end QC phase (after Z-01)

S-055 deferred the browser end-to-end run of the Vue portals until an environment existed (S055-D2). Z-01 closes the
programme; this phase runs that check against a **local** stack instead of waiting for a deployed one.

| Step | What | Tooling |
|---|---|---|
| 1 | Manual smoke + functional suite for Admin (Vue), Provider (Vue) and the client app (Flutter), with a coverage matrix against the stories and this register | `qc-test-plan` |
| 2 | Admin and Provider portals screen by screen — **done:** `e2e/` + [`e2e/report.md`](e2e/report.md) (desktop + a mobile viewport) on the latest `feature/ui-unified-shell`, `.env` pointed at the .NET API locally (never committed) | `screen-test` (Playwright) |
| 3 | Client app on an Android emulator (API at `10.0.2.2:<port>`), black-box flows kept outside the Flutter repo | Maestro — **done:** `e2e/mobile/` + [report](e2e/report.md#client-app-android-emulator-maestro) |

Inputs: `frontend-handoff/FE-47-consolidated.md` (what the front ends still lack — failures there are expected, not new
findings), `docs/qc/` (the earlier QC suite). Findings are kept in `docs/qc/e2e/report.md`, not in the register: every story is delivered and the register fence
refuses an open row whose closing story is delivered (decision 2026-12-10, owner's delegation).
