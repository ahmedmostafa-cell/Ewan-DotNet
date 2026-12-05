# Deep Review: S-020 Settings & Help Pages

> **SELF-REVIEW** (loop approach A).

## A. Verdict
**PASS** — findings fixed on the branch.

## B. Findings
Issue 1: [HIGH] `contacts.phone_code` (stored by both apps' contact forms) was missing from the new schema — additive
migration `ContactPhoneCode` (one nullable column; SQL read).
Issue 2: [MEDIUM] ContactRequest rewrites its input before validating (`user_id` from the token; `filter_mobile_number`
on `phone`) — reproduced with a `ValidationOverrides` view, so messages and stored values match (exact golden incl.
Arabic-digit phones).
Issue 3: [MEDIUM] SettingController::store answers `$setting->fresh()` of the collection loaded *before* the upserts —
settings created by the request are not listed; reproduced and tested. Its message key has no translation file and
prints as the key (recorded).
Issue 4: [MEDIUM] `PhpInput.Text(true)` gave .NET's `"True"`; PHP gives `"1"` — fixed (unit-tested); affects any boolean
stored as text.
Issue 5: [LOW] Evaluator gained `integer` (FILTER_VALIDATE_INT), `url`, `email`, `max`; `url`/`email` approximate Laravel's
regex/RFC checks (clarification 2) — the recorded validation goldens match exactly.

## C. Coverage validation
✓ spec FR-001…FR-006 · ✓ tasks T001–T006

## IMPLEMENTATION FIX TASK
Story: S-020
Fix the following issues: (none — all findings fixed on the branch)
