# Plan: S-006
## Clarifications (loop-answered)
- Q: How to prove parity without Laravel routes? → A: `tools/compat/request-parity-probe.php` drives Laravel's own `Illuminate\Http\Request`, Symfony override and the app's two input middleware over 23 cases; JSON committed; .NET compared type-exactly (floats tagged).
- Q: Why read multipart manually? → A: `IFormCollection` groups duplicate names and loses order; PHP's last-wins depends on order.
- Q: Invalid override response? → A: Laravel turns SuspiciousOperationException into a rendered error; exact status/body is S-008's (matrix row `branch:S-008:invalid-method-override`); S-006 answers 404 provisionally.
## Accepted differences
- Percent-encoded **invalid UTF-8** in query/urlencoded input: PHP keeps the raw bytes, .NET decodes to U+FFFD. None of the three consumers sends such input (they percent-encode UTF-8).

## Structure
`src/Ewan.API/Compat/Input/{PhpMap,PhpFormParser,RequestInputReader,LaravelInputTransforms,MethodOverride,LaravelInput,LaravelInputMiddleware,RequestSizeLimit}.cs`; pipeline: RequestSizeLimit → LaravelInput → UseRouting. Tests: `Ewan.UnitTests/Compat/*`; golden `S-006/request-limits/body-over-limit` (+ harness `{{repeat:c:n}}` macro).
