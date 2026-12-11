# Tasks: E-01 (E2E-01, E2E-02, E2E-03)

- [x] T001 `RateLimitOptions` (Application/RateLimiting), limiter takes the limit per call; `LaravelThrottleFilter` picks 240 (setting) per user, 60 per IP
- [x] T002 Bind `Laravel:AuthenticatedRateLimit` (Infrastructure DI; invalid/≤0 → default); compose `AUTHENTICATED_RATE_LIMIT`, `.env.example`, deploy settings table
- [x] T003 Golden replay host pins `Laravel:AuthenticatedRateLimit=60` (recordings carry Laravel's 60)
- [x] T004 `UnreadableImageException`; `LaravelUploads.UploadImage` maps re-encoder `InvalidOperationException`/`NotSupportedException`
- [x] T005 `UploadedFileContent.FieldName`; `RequestInputReader.FieldPath` (PHP array positions)
- [x] T006 `LaravelErrors.UnreadableImage` + middleware mapping (422, localized `validation.image`)
- [x] T007 Middleware: `OperationCanceledException` while `RequestAborted` → 499, Debug log
- [x] T008 Tests: `RateLimiterTests` (E01 fact + headers), `E2EFindingsTests` (uploads, field paths, reader, 422 ar/en, 499, non-abort 500)
- [x] T009 Red demo (rate limit = security): limit selection mutated → 2 tests fail; restored
- [x] T010 Gates: build 0 warnings, format clean, unit 1637/1637, full contract replay, CI
- [x] T011 `docs/qc/e2e/report.md`: E2E-01..03 marked fixed by E-01
