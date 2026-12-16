# Analysis: G-09

| Check | Result |
|---|---|
| Sites | `DeleteProviderCategory` handler (the only throw of the route); `WalletEndpoints` (the only wallet movement resources: `Movement` for client/provider lists and `charge`, `DashboardMovement` for the dashboard); `HostCommands.Parse` + `Program.cs` (the only command dispatch) |
| Consumers | Vue Admin #62 handles 422 on `delete_provider_category` (toast with the message); wallet screens ignore unknown keys (Flutter decodes known fields; Vue reads by name); `import-storage` is used only from the service shell |
| Spec ↔ plan ↔ tasks | FR-1 → T002; FR-2 → T003; FR-3 → T004; FR-4 → T005, T009; FR-5 → T011; FR-6 → T006 |
| One declaration | `OrderRef` is the single order rendering for all three wallet resources; `StaticAssets.PublicDiskRoot` is reused for the import target (same folder `/storage/*` serves) |
| Contract | S-049 / S-050: `data.order` (charge) and `data[*].order` (lists) absent → present, 13 deltas; dashboard steps print `null` as before (no golden movement has an order) |

## Findings applied
- **F1 (high, applied):** zip-slip. Entries are resolved and checked against the disk root before the first write, so a bad archive leaves the disk untouched (unit test).
- **F2 (medium, applied):** a Drive viewer link returns HTML; it is reported as `InvalidDataException` ("not a zip") and the download is deleted; the deploy guide gives the direct-download URL form.
- **F3 (medium, applied):** the download goes to the volume (`StorageRoot`), not `/tmp`, because the archive can be larger than the container disk.
- **F4 (low, applied):** register fence names G-08 as final; G-09 becomes final (decision 5).

No CRITICAL/HIGH findings open.
