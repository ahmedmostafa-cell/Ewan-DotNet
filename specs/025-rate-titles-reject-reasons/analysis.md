# Analysis: S-025
| ID | Severity | Finding | Resolution |
|---|---|---|---|
| A1 | HIGH | .NET FKs on `ratings.rate_title_id` / `orders.reject_reason_id` restrict, while Laravel sets them to null — deletes would 500. | FR-005, explicit SET NULL in the delete transaction; red demo R4. |
| A2 | HIGH | Reject reasons lack `category_id`/`desc`, and `type` is non-null. | FR-001 migration. |
| A3 | MEDIUM | Two statuses for "store" in one story (201 resource vs 200 hand-built json) are easy to swap. | FR-002 golden exact status; red demo R1. |
| A4 | MEDIUM | Seed names differ (Laravel recorder seed vs SimulationSeeder). | Captures; exact paths limited to seed-independent fields. |
| A5 | LOW | Reject-reason update with a null name is a Laravel 500. | FE-8 fail body. |
