# Feature Specification: Side-Effect Services (S-012)
**Branch**: `012-side-effects` · **Created**: 2026-12-04 · **Input**: design §6.1 row 12; analysis 06 §4; rule 34; S-003 SC-003 carry-over (capture proof).

## Context & ground-check
Measured in Ewan-Laravel origin/release `app/Http/helpers.php`: `setting()`, `pushFcmNotes()` + `send()` + `getToken()` (FCM v1, project ewanapp-119ff, Google service-account OAuth per send), `send_sms()` (Guzzle, OurSMS, `dests = "966".$mobile`); every notification's `toFcm()` funnels through `pushFcmNotes`; database channel rows. Harness: the recording capture (http-https-echo) had never yielded a side effect. **Scope**: greenfield + harness fix.

## Requirements
- FR-001 Push: distinct Android then iOS device tokens (Laravel's SQL), per token OAuth + FCM POST with Laravel's payloads; count HTTP 200s; "No Users" for an empty list; OAuth transport failure → empty bearer; OAuth answer without token → error.
- FR-002 SMS: form `token, src, dests, body` (http_build_query encoding), 10 s timeout; 200 → success array; anything else throws.
- FR-003 `setting()` semantics (absent → false; project_name default; logo URL; phone/phones from the JSON array).
- FR-004 Notification rows (uuid, type, App\Models\User, data JSON, Riyadh timestamps).
- FR-005 Capture works on both sides: recorded Laravel goldens contain push/SMS side effects; the .NET replay captures its own calls identically.

## Success criteria
SC-001 .NET push and SMS produce exactly the side effects recorded from Laravel (S-052, S-026 goldens). SC-002 goldens with UUID-keyed inserts are stable across recordings. SC-003 every rule red-demonstrated.
