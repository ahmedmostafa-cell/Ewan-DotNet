# Feature Specification: Shared Write Primitives (S-014)
**Branch**: `014-write-primitives` · **Created**: 2026-12-04 · **Input**: design §6.1 row 14, §6.2 (cross-unit writers); rule 35.

## Context & ground-check
Measured in origin/release: `Traits\Cart::addGuestDataToUserCart`, `favGuestAndUser` (helpers), Dashboard `CountryController@update` cascade (the change check compares against a non-existent `phonecode`, so the cascade runs whenever a phone_code is sent), Dashboard `ProductController@updateQuantity` (atomic increment, soft-deletable detail), checkout stock in `Traits\OrderOperation` (read-then-assign on the provider detail and the product's FIRST detail), coupon usage increment, Client `WalletController@charge`. **Scope**: greenfield.

## Requirements
- FR-001 Each primitive issues Eloquent's statements (text and order; information_schema guard reads excepted) and leaves identical rows.
- FR-002 Laravel's quirks preserved (first-detail assignment, cascade semantics, no-op updates skipped when not dirty, stock cap on merge, ledger arithmetic).

## Success criteria
SC-001 all 11 recorded cases match statement-for-statement and row-for-row. SC-002 replay ids equal Laravel's (AUTO_INCREMENT reseeded). SC-003 red demos.
