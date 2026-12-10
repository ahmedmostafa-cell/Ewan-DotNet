# Tasks: F-05 — cash collections and withdrawal flows

- [x] T001 Ground check (spec table): wallet payments, refunds, top-ups exist; cash collections table without routes; withdrawal gaps F206/F207/F228.
- [x] T002 `CashCollectionHandlers`: pending, list, record, correct over one live-row rule; order row lock on writes.
- [x] T003 `CashCollectionEndpoints` + `Program.cs`.
- [x] T004 Withdrawals: `MyWithdrawals` + `GET {side}/withdrawals`; decision carries the requester → notice; provider request notifies staff.
- [x] T005 Lang en/ar: cash messages, withdrawal status names.
- [x] T006 Keys: generator `ADDITIONS` (4), Finance label, title, accountant grants; unit additions count 18.
- [x] T007 `CashCollectionTests` (Category F05, 5 tests).
- [x] T008 Approved routes (6), active stories.
- [x] T009 Red demos: R1 corrected rows counted live, R2 an order collected twice, R3 card orders pending, R4 note rule skipped, R5 notice on a failed decision.
- [x] T010 Register (F206, F207, F228, DEC-F05, FE-43), matrix rows, FE-43.
- [x] T011 Pre-push: unit, format, affected suites, full contract replay (superadmin-menu values; S-050/S-049 withdrawal goldens).
