# Deep review: G-07 seed order limit and rating titles

Read every changed file (`git diff g06-client-ban`): both seeder files, the shared assertions and two test classes, FE-53, the register.

| # | Severity | Finding | Outcome |
|---|---|---|---|
| 1 | — | Evaluation order of the rating's random draws is the same as before (title draw, stars, then emoji inside the initializer), so the seeded stream is unchanged; the R02 same-seed and count facts pass untouched. | Correct as built |
| 2 | — | All three catalogue-variant sites set the limit; the fact reads every `product_variants` row, so a missed site fails it. | Correct as built |
| 3 | Low | The title rule assumes titles are seeded best first; both title lists are (`SeedData.RateTitles`, `building-catalog.json` `rateTitles`). Documented on `TitleFor`. | Accepted |

No CRITICAL / HIGH / MEDIUM findings.
