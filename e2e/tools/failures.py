import json, re, sys
sys.stdout.reconfigure(encoding='utf-8')
r = json.load(open('test-results/results.json', encoding='utf-8'))
want = sys.argv[1:]
def walk(s):
    for sp in s.get('specs', []):
        for t in sp['tests']:
            for res in t['results']:
                if res['status'] != t.get('expectedStatus', 'passed') or any(sp['title'].startswith(w) for w in want):
                    print('##', t['projectName'], sp['title'], res['status'], 'expected', t.get('expectedStatus'))
                    for e in res.get('errors', []): print(re.sub(r'\x1b\[[0-9;]*m', '', e.get('message', ''))[:1200])
    for c in s.get('suites', []): walk(c)
for s in r['suites']: walk(s)
