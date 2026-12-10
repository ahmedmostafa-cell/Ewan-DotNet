# Tasks: Q-05

- [x] T001 Ground-check (11 rows): Laravel, .NET, Vue Admin / Vue Provider / Flutter call sites; exists-vs-missing in spec.md
- [x] T002 F305: `DashboardAccess.Authenticated` for logout; gate 401 for non-active-staff, 403 for missing permission
- [x] T003 F307: legacy route-name normaliser + catalog-key validation on permission store/update
- [x] T004 F309: role delete refused only while a user holds it
- [x] T005 F310: profile e-mail rule `required|email|unique`
- [x] T006 F317: superadmin permissions and side bar
- [x] T007 F407: six settings keys editable
- [x] T008 F415: `provider_add_product` gates own-product store/update (the provider category list stays unfiltered, decision 8)
- [x] T009 E5: random OTP everywhere, code exposure behind `Otp:ExposeCodes`
- [x] T010 E7: `exp` claim with `Laravel:JwtTtlMinutes`, legacy cutoff, revocation TTL
- [x] T011 Q02-N1: provider account guard on authenticated provider groups (logout exempt)
- [x] T012 S025-I7: validate before lookup in the City, District, Color, Size and Feature update handlers (Country and Category keep Laravel's order, decision 12)
- [x] T013 Tests: Q05 integration facts per row (bug case + legitimate case), unit facts for normaliser and JWT; flip the tests that pinned the old behaviour
- [x] T014 Replay S-003/S-005; `deltas/Q-05.json`
- [x] T015 Red-first demos R1–R11
- [x] T016 Traceability rows, FE-37, open-points (11 rows closed, Q-06 split), runbook (Otp, Jwt), analysis, deep review, verification record
