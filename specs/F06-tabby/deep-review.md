# Deep review: F-06 Tabby (self-review, loop policy)

Scope read: `TabbyPayments.cs`, `TabbyFeatures.cs`, `TabbyGateway.cs`, `TabbyRefundWorker.cs`, `TabbyEndpoints.cs`,
`CheckoutFeatures.cs`, `OrderMoney.cs`, `ReturnFeatures.cs`, `IAppDb.cs`, `DependencyInjection.cs`, `Program.cs`, lang
en/ar, `TabbyTestHost.cs`, `CheckoutEndpointTests.Tabby.cs`, runbook, approved routes, open points, matrix, FE-44.

| # | Severity | Finding | Resolution |
|---|---|---|---|
| 1 | HIGH | The webhook endpoint read the raw request body, but the input middleware had already consumed it: every webhook was silently ignored (found by the test, not by inspection). | The body is re-encoded from the parsed input (`LaravelInput().All`); the webhook tests pay orders through it. |
| 2 | HIGH | The app's confirmation and Tabby's webhook can arrive together and capture twice. | The payment row is locked before Tabby is asked; the concurrent test asserts one capture; the settled-payment path answers without calling Tabby. |
| 3 | HIGH | Tabby money refunded to the wallet would let the buyer keep the money while still owing Tabby. | Tabby allocations write `requested` refunds sent by the worker (red demo R4). |
| 4 | MEDIUM | A capture done at Tabby whose answer is lost would leave the payment open forever and a retry would capture again. | A `CLOSED` payment of the right amount is recorded without a new capture (test). |
| 5 | MEDIUM | A buyer may open several sessions for one order and approve more than one. | The second confirmation finds the orders paid (not payable) and closes that authorization — no second charge. |
| 6 | MEDIUM | Coverage: pattern checks on session fields would leave branches untestable. | The gateway guarantees a created session carries payment id and page (else "no answer"), so the handler checks `Created` only. |
| 7 | LOW | Returns refunded only `card`/`wallet` orders. | Every non-cash order (same branch count; `tabby` included). |
| 8 | LOW | The refund worker runs in each API instance; two replicas could both send one refund. | One API service today (Railway); the operation key is sent as Tabby `reference_id`. Recorded in the runbook. |
| 10 | LOW | The matrix check found test evidence only in a file named after the class; the Tabby tests are a partial `CheckoutEndpointTests.Tabby.cs`. | The resolver also reads `Type.*.cs` (a matrix test case pins it). |
| 9 | INFO | Tabby API shapes are from the public v2 documentation, not yet a sandbox. | All HTTP shapes live in `TabbyGateway`; BA-05 runbook step 4 is the sandbox check. |

Red demos (`evidence/red/`): R1–R5 all red (R3 first failed to launch — a NUL in the mutation text; rewritten).
