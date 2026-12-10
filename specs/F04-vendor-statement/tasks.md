# Tasks: F-04 — vendor statements and payouts

- [x] T001 Ground check (spec table): ledger posted by S-045/S-047/F-03; payouts and cash tables without routes; lookups gated by admin keys.
- [x] T002 `VendorStatementHandlers`: list (decision 1), statement (decision 2), payout (decision 3) over one `FiguresAsync`.
- [x] T003 `VendorStatementEndpoints` + `Program.cs`; `IAppDb.VendorPayouts`.
- [x] T004 Lang en/ar: payout messages, ledger type names.
- [x] T005 Keys: generator `ADDITIONS` (3), `SeedData` Finance label + title + accountant grants, `payout` action title, control permission.
- [x] T006 Staff lookups in the generator (decision 5); countries list keeps its key; unit catalog cases.
- [x] T007 `VendorStatementTests` (Category F04, 4 tests).
- [x] T008 Approved routes, active stories, unit additions count 14.
- [x] T009 Red demos: R1 payout above balance, R2 cancelled orders taken, R3 balance from the period, R4 no lock (two payouts overdraw), R5 accountant lookups refused.
- [x] T010 Register (F303, F304, F500, DEC-F04, FE-42), matrix rows, FE-42 handoff.
- [x] T011 Pre-push: unit project, format, affected suites, full contract replay (superadmin-menu values for the new keys).
