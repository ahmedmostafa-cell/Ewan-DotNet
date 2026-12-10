# Tasks: F-01

- [x] T001 Ground-check in spec.md
- [x] T002 `IAppDb.DeliveryAgents`
- [x] T003 `DeliveryAgentFeatures.cs`: page (keyword, is_active, newest first, 10/page), active list, find, save (rules per decision 2, country digit rule, unique phone), destroy (refused with history)
- [x] T004 `DeliveryAgentEndpoints.cs`: six routes on `MapDashboard().RequireLaravelAuth()`; `Program.cs` maps them
- [x] T005 Permission catalog: generator `ADDITIONS` list → `delivery_agents.*` entries; regenerate `dashboard-permissions.json`
- [x] T006 Seeder: "delivery_agents" under the Orders label, titles, accountant `index`/`show`
- [x] T007 Approved route additions (six rows), traceability matrix rows
- [x] T008 Integration tests (Category=F01): every route, each rule, refused delete, 403 without the key
- [x] T009 Red demos (risk-based): refused delete, permission gate, unique phone
- [x] T010 FE-39, open-points (DEC-F01 closed), analysis, deep review, verification record
