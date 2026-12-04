"""Keeps docs/traceability/matrix.json in step with the route manifest and the 37 compat rules (S-005).

Adds a row for every manifest route and every compat rule that is missing; never deletes evidence.
Usage: python tools/traceability/sync_matrix.py
"""
import json, pathlib, re

root = pathlib.Path(__file__).resolve().parents[2]
manifest = root / "docs/dotnet-migration/route-story-manifest.md"
matrix_path = root / "docs/traceability/matrix.json"

# analysis/10-contract-reconciliation.md §7 — rule → owning story (design §6.1)
RULES = {
    1: ("Same hosts, /api prefixes, paths and verbs incl. typos", "S-005"),
    2: ("Add, never rename: approved additions only", "S-005"),
    3: ("Unknown route 404 JSON; 405/429 -> 403 Arabic", "S-008"),
    4: ("CORS any origin/method/header, no credentials", "S-008"),
    5: ("Throttle 60/min per user or IP with X-RateLimit headers", "S-010"),
    6: ("_method override (POST; header, body, query; GET/PUT/PATCH/DELETE)", "S-006"),
    7: ("multipart, urlencoded and JSON bound on every action", "S-006"),
    8: ("PHP bracket keys, last-wins, sparse indexes", "S-006"),
    9: ("Unknown fields ignored", "S-006"),
    10: ("TrimStrings (except passwords) + empty string to null", "S-006"),
    11: ("color_ids/size_ids/features as bracket arrays or JSON-array strings", "S-006"),
    12: ("Bodies on DELETE/PATCH/PUT multipart accepted and ignored", "S-006"),
    13: ("Numbers: whole floats without .0; ids integers", "S-007"),
    14: ("Booleans exactly as Laravel per field (true/false vs 0/1)", "S-007"),
    15: ("Objects never [] when single; object-keyed image maps reproduced", "S-007"),
    16: ("Success = 2xx; every body a JSON object; status kept", "S-007"),
    17: ("message vs messages per endpoint", "S-007"),
    18: ("Validation 422 shape with translated messages", "S-008"),
    19: ("Per-endpoint odd status codes are contract", "S-008"),
    20: ("Never an exception key or HTML on 4xx; 500 body", "S-008"),
    21: ("Pagination shapes per endpoint (links/meta, page sizes, none)", "S-007"),
    22: ("Extra top-level siblings of data", "S-007"),
    23: ("JWT compatibility: HS256, tymon claims, no exp, blacklist", "S-009"),
    24: ("Every user-returning endpoint includes token", "S-009"),
    25: ("Authorization parity + optional-auth guest", "S-009"),
    26: ("Language from raw Accept-Language; fixed Arabic strings", "S-008"),
    27: ("Bilingual payloads ar/en/urd objects vs flattened", "S-007"),
    28: ("Enum strings unchanged", "S-007"),
    29: ("Typo'd keys and formats are contract", "S-007"),
    30: ("Dates: Riyadh formats, ISO micros Z, diffForHumans", "S-007"),
    31: ("Image URLs absolute, same layout and file names", "S-011"),
    32: ("Upload handling in write handlers, same validation", "S-011"),
    33: ("GETs that mutate stay GETs (cart read, notification reads, search, profile, managers active)", "S-051"),
    34: ("Notifications storage and FCM payload shapes", "S-012"),
    35: ("Guest identity via guest_token, merge on login", "S-014"),
    36: ("Known 500s and 200-with-fail bodies reproduced unless signed off", "S-008"),
    37: ("Payment trust model unchanged (escalation E1)", "S-043"),
}

def load():
    if matrix_path.exists():
        return json.loads(matrix_path.read_text(encoding="utf-8"))
    return {"rows": []}

def main():
    data = load()
    rows = {r["id"]: r for r in data["rows"]}
    for line in manifest.read_text(encoding="utf-8").splitlines():
        m = re.match(r"^\| (S-\d{3}) \| ([A-Z|]+) \| `([^`]+)` \| `([^`]+)` \|$", line)
        if not m:
            continue
        story, methods, path, action = m.groups()
        method = methods.split("|")[0]
        rid = f"route:{method} {path}"
        row = rows.setdefault(rid, {"id": rid, "kind": "route", "evidence": []})
        row.update({"owner": story, "source": action, "description": f"{method} {path} behaves as Laravel (all branches)"})
    for number, (title, owner) in RULES.items():
        rid = f"compat:R{number:02d}"
        row = rows.setdefault(rid, {"id": rid, "kind": "compat", "evidence": []})
        row.update({"owner": owner, "source": f"analysis/10-contract-reconciliation.md §7 rule {number}", "description": title})
    data["rows"] = sorted(rows.values(), key=lambda r: (r["kind"], r["id"]))
    matrix_path.parent.mkdir(parents=True, exist_ok=True)
    matrix_path.write_text(json.dumps(data, indent=2, ensure_ascii=False) + "\n", encoding="utf-8", newline="\n")
    kinds = {}
    for r in data["rows"]:
        kinds[r["kind"]] = kinds.get(r["kind"], 0) + 1
    print(f"matrix: {len(data['rows'])} rows {kinds}")

if __name__ == "__main__":
    main()
