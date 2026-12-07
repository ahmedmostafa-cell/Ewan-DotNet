# Deep Review: S-040 — client favourites

**Verdict:** PASS (pending the full gate, T005)

## Evidence
- Golden `S-040/favourites/favourites` recorded from Laravel and replayed on .NET: 1/1.
- `FavouriteEndpointTests` (S040): 2/2, twice in a row against the shared DB; no coverage gaps in `FavouriteFeatures.cs` or the S-040 endpoint lines.
- Red demos R1–R5: each mutation fails its test (`evidence/red/`); sources restored and rebuilt.

## Findings
| ID | Severity | Finding | Status |
|---|---|---|---|
| F1 | HIGH | Body id validated instead of the route's (draft). | Fixed (decision 1). |
| F2 | MEDIUM | The first tests could not tell a token-less guest from nobody, nor a user's guest-token rows from theirs (R1, R2 survived). | Fixed: the test now creates both kinds of row. |
| F3 | LOW | Raw provider JWT in goldens (S-037/38/39 too). | `data.token` masked as `jwt`; goldens re-recorded. |
