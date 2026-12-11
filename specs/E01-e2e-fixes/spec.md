# E-01: backend fixes from the E2E run (E2E-01, E2E-02, E2E-03)

**Source:** `docs/qc/e2e/report.md` "Findings (new in this run)". The owner asked on 2026-12-11 to fix all three.
E2E-04 is a front-end observation that could not be reproduced. It stays in the report as "watch".

## Scope (ground check)

| Finding | Exists today | Change |
|---|---|---|
| E2E-01 rate limit reached by normal use | `LaravelRateLimiter` (`MaxAttempts = 60`, const), `LaravelThrottleFilter` (key = user id on `auth:api` routes, else client IP) | extend |
| E2E-02 corrupt image → 500 | `LaravelUploads.UploadImage` → `IImageReencoder.Reencode` throws `InvalidOperationException` / `NotSupportedException`; `LaravelExceptionMiddleware` renders unknown exceptions as 500 | extend |
| E2E-03 aborted request logged as 500 | `LaravelExceptionMiddleware` catches every exception, logs at Error | extend |

Scope: **extend-only**. No schema change, no new route.

## Requirements

- **FR-1 (E2E-01).** Requests on `auth:api` routes (counted per user) use a configurable limit,
  `Laravel:AuthenticatedRateLimit` (env `Laravel__AuthenticatedRateLimit`), default **240 per minute**. Values that are
  missing, not a whole number, or ≤ 0 fall back to the default. Requests counted per client IP (public routes, sign-in)
  keep **60 per minute**. `X-RateLimit-Limit` / `X-RateLimit-Remaining` report the limit that applied.
- **FR-2 (E2E-01).** Over the limit still answers **403** (Laravel parity; the front ends handle 403 today).
- **FR-3 (E2E-02).** When an uploaded image cannot be decoded or has a type the image pipeline cannot re-encode, the
  request answers **422** in Laravel's validation format, keyed by the upload's form field (Laravel dotted path,
  e.g. `image`, `images.0`), with the localized `validation.image` message ("The image must be an image." /
  the Arabic text). Nothing is written to disk.
- **FR-4 (E2E-03).** An `OperationCanceledException` raised while the client's request is aborted
  (`HttpContext.RequestAborted` cancelled) is not logged as an error and does not render a 500. It is logged at Debug,
  and the status is 499 when the response has not started.

## Clarifications (decisions taken for the owner, per standing rule)

1. **Limit value 240/min for signed-in users.** One dashboard screen fires about 11 calls. 240 allows about 20 screen
   changes per minute per user. It stays well below abusive rates and remains a per-user limit shared across API
   instances (Redis).
2. **Anonymous traffic stays 60/min.** It protects sign-in and code endpoints against guessing, and many users never
   share one IP behind the app's normal networks.
3. **403, not 429.** Changing the status would change what the three front ends see. A 429 can be scheduled with a
   front-end change later.
4. **Golden replay keeps 60.** The recorded Laravel answers carry `X-RateLimit-Limit: 60` on every step. The replay
   host sets `Laravel:AuthenticatedRateLimit=60`, so the contract stays checked exactly. The new default is proved by
   unit tests.
5. **Field key for E2E-02.** Multipart part names are converted to Laravel's dotted path (`a[b][0]` → `a.b.0`).
   A trailing `[]` gets the zero-based index of the part among the parts with the same name, as PHP assigns it.
6. **Only cancellation while the client is gone is silenced.** Any other exception, including an
   `OperationCanceledException` without an aborted request (a server timeout), stays a logged 500.

## Acceptance

- Unit: limiter uses the given limit; the filter applies 240 for users and 60 for IPs, with headers; the options parse
  and fall back to the default.
- Unit: unreadable image → `UnreadableImageException` with the field; middleware → 422 body in `ar` and `en`; field-name
  conversion.
- Unit: aborted request → no Error log, status 499; cancellation without abort → 500 as before.
- Full contract replay unchanged (116/116); CI green with the coverage gate.
