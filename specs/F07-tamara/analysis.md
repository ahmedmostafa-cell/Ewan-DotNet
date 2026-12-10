# Analysis: F-07

| Check | Result |
|---|---|
| Ground check | F-06's instalment flow existed for Tabby only; ledger, lang name and pay type ready; no Laravel code |
| Spec ↔ tasks | each decision has a task and a test; red demos on authorise-before-capture, token signature, token expiry, refund routing and status mapping |
| One declaration | the flow: `InstallmentHandlers` (both gateways); instalment pay types: `InstallmentMethods.All` (routes, refund routing); HTTP plumbing: `GatewayHttp`; each gateway's shapes and status map: its own file |
| Money | unchanged rules from F-06, now per gateway; Tamara's approved order is authorised then captured for the exact amount, once; a mismatch cancels the authorization; Tamara money is refunded to Tamara |
| Security | notifications need an HS256 token signed with the notification key (constant-time), `alg` pinned (no `none`), `exp` honoured |
| Regression | F-06 tests pass after the generalisation with only type/config renames in the test code |
| Consumer contract | additive: pay type `tamara` (with keys), three routes; config key `Tabby__RefundIntervalSeconds` → `Payments__RefundIntervalSeconds` (never deployed) |
| Migration | none |

No CRITICAL/HIGH findings open.
