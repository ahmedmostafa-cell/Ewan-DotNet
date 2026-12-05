# Analysis: R-04

| ID | Severity | Finding | Resolution |
|---|---|---|---|
| A1 | HIGH | Stripping `sideEffects` from goldens would break `SideEffectParityTests` and lose the push/SMS payload contract the phones receive. | FR-004 keeps side effects in the golden; only db/redis are dropped (clarification 1). |
| A2 | HIGH | The recorder (Laravel side) still needs a resettable legacy DB; deleting `SharedMySql`/`SeedLoader` from `Ewan.Golden` would break recording. | Plan: they move to the recorder project; legacy seeds and provisional schema stay as recorder inputs. |
| A3 | MEDIUM | `SeedEmptyAsync` expects a migrated empty DB; replay reset must match seed name. | Plan design note; T010. |
| A4 | MEDIUM | Removing `Ewan.Gateway` touches the sln, unit/integration csproj refs and `ArchitectureFenceTests`. | T011 lists them; fence (T004) asserts the project is gone. |
| A5 | MEDIUM | `LaravelAuth.Login(User)` signature changes type; no endpoint calls it yet, unit tests do. | T006 updates the tests. |
| A6 | LOW | `LaravelIdentityOptions` doc cites `laravel-compat/config/trustedproxy.php`. | T011 rewrites the doc comment (folder deleted). |
| A7 | LOW | Unit `SeedLoaderTests` tests a type moving to the recorder. | Moves with it or is retired if the recorder has no unit-test project — retire, recorder is a tool. |

Coverage: FR-001 T001/T006 · FR-002 T002/T007 · FR-003 T005/T008 · FR-004 T003/T009 · FR-005 T010 · FR-006 T011/T012 ·
FR-007 T004 · FR-008 T013 · SC-006 T015. No unmapped tasks.
