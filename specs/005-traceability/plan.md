# Plan: S-005
## Clarifications (loop-answered)
- Q: Can Laravel branches be enumerated automatically? → A: No reliable PHP branch extraction exists in the toolchain; branch rows are authored per route story during its ground-check (the story already reads every line behind its routes) and enforced by the evidence check once delivered.
- Q: Where does "delivered" come from? → A: `tests/Ewan.ContractTests/active-stories.txt` — one list drives golden replay and the gate.
- Q: Compare route parameters by name? → A: No — `{country}` vs `{id}` do not change the URL a consumer sends; parameters are normalised to `{}` / optional `{?}`.
## Structure
`docs/traceability/{matrix.json,README.md}` · `tools/traceability/sync_matrix.py` · `docs/architecture/approved-route-additions.md` · `tests/Ewan.ContractTests/Traceability/{TraceabilityMatrix,MatrixTests,RouteTableGateTests}.cs`.
