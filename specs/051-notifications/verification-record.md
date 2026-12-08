# Verification Record: S-051 — client and provider notifications

**Date:** 2026-12-08 · **Branch:** `p35-notifications` (stacked on S-050) · **Verifier:** Claude (approach A; decisions taken on the owner's behalf)

## Evidence
| Gate | Result |
|---|---|
| Golden `S-051/notifications` (50 steps; notifications created by recorded Laravel actions, recorded from Laravel) | replays 1/1 |
| `NotificationEndpointTests` (Trait S051) | 2/2 pass; integration module alone covers the new classes 100% line + branch |
| Red demos R1–R6 (`evidence/red/`) | each fails its target test; sources restored |
| Migration | none |
| Full suite + coverage gate | run on the PR branch (recorded in the PR) |

## Decisions taken for the owner (please review)
`spec.md` Clarifications: all reproduced from Laravel (decision 1: opening the list marks every notification read; decision 2: a title without the request locale fails as PHP). Golden exact paths exclude texts that carry order ids (they differ between the Laravel and .NET seeds).

## Frontend impact
`frontend-handoff/FE-27-notifications.md`.
