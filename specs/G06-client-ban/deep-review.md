# Deep review: G-06 client ban / unban

Read every changed file (`git diff main`): endpoints, handlers, view, catalog + generator, seed label, lang, tests, register, deltas.

| # | Severity | Finding | Outcome |
|---|---|---|---|
| 1 | — | Order of checks: the client is looked up (404) before `ban_reason` is validated, as Laravel's route-model binding runs before a FormRequest. | Correct as built |
| 2 | — | Flag and reason are written together in `StandingAsync`; unban clears the reason, so a stale reason never shows on an unbanned client (red demo R2). | Correct as built |
| 3 | — | Enforcement reuses `AccountStanding.Of` (per request), so no token store is touched and unban needs no new login. | Correct as built |
| 4 | — | The shared `SimpleUser` resource is unchanged; the ban keys reach only the two client lists (`Item(..., withBan)`), checked by the provider-list assertion. | Correct as built |
| 5 | Low | `ban_reason` is kept as sent (after the input's trim); no HTML or length issue beyond the 250 limit, and the app prints it in its own message. | Accepted |
| 6 | Low | Red demo R1's evidence diff also lists the `"ban"` label line because the restore was compared against `HEAD`; the mutation itself is the `client.ban` line only. | Noted in the verification record |

No CRITICAL / HIGH / MEDIUM findings.
