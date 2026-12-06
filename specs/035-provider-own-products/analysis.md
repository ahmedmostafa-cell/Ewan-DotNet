# Analysis: S-035
| ID | Severity | Finding | Resolution |
|---|---|---|---|
| A1 | HIGH | Any provider can update/delete any product. | Decision 2; red R2. |
| A2 | HIGH | Keyword search leaks other providers' products. | Decision 1; red R1. |
| A3 | HIGH | V1 bypasses verification. | Decision 5; red R5. |
| A4 | HIGH | Offer updates always fail in Laravel. | Decision 3; red R3. |
| A5 | MEDIUM | Delete vs order history. | Decision 4; red R4. |
| A6 | MEDIUM | Popular sorts always 500. | Decision 7; integration. |
| A7 | MEDIUM | V2 never writes `code`. | Decision 6. |
| A8 | MEDIUM | Validator lacks gt/lt. | Added with Laravel 8 semantics + unit tests. |
| A9 | LOW | Laravel seed puts colour/size flags on roots, .NET on leaves. | Colour-flag refusal kept out of goldens; integration covers it. |
| A10 | LOW | The recorder sends no files, so no store succeeds in a golden. | Integration covers the success paths. |
