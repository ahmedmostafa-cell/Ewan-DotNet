import { chromium } from '@playwright/test';
const [base, state, ...paths] = process.argv.slice(2);
const b = await chromium.launch(); const c = await b.newContext({ storageState: state, viewport:{width:1440,height:900} }); const p = await c.newPage();
for (const path of paths) {
  await p.goto(base+'/'+path, { waitUntil: 'networkidle' }); await p.waitForTimeout(1000);
  console.log('=== '+path+' -> '+p.url().replace(base,''));
  console.log('H', (await p.$$eval('h1,h2,h3', es=>es.map(e=>e.innerText.trim()).filter(Boolean))).slice(0,4).join(' | '));
  console.log('TH', (await p.$$eval('table thead th', es=>es.map(e=>e.innerText.trim()))).join(' | '));
  const els = await p.$$eval('main input,main button,main select,main textarea,main a[href*="/"],form input,form button', es => [...new Set(es.map(e => `${e.tagName}${e.type?':'+e.type:''} n=${e.name||e.id||''} ph=${e.placeholder||''} t=${(e.innerText||e.getAttribute('aria-label')||'').trim().slice(0,30)} href=${e.getAttribute('href')||''}`))]);
  console.log(els.slice(0,40).join('\n'));
}
await b.close();
