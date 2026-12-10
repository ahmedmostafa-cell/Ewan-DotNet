import { chromium } from '@playwright/test';
const [base, state, ...paths] = process.argv.slice(2);
const b = await chromium.launch(); const c = await b.newContext({ storageState: state, viewport:{width:1440,height:900} }); const p = await c.newPage();
p.on('response', r => { if (r.url().includes('/api/')) console.log('  API', r.status(), r.request().method(), r.url().replace(/^https?:\/\/[^/]+/,'')); });
p.on('pageerror', e => console.log('  PAGEERROR', e.message));
for (const path of paths) {
  console.log('=== '+path);
  await p.goto(base+'/'+path, { waitUntil: 'networkidle' }); await p.waitForTimeout(1000);
  console.log('  URL', p.url().replace(base,''), 'ROWS', await p.locator('table tbody tr, li.ew-mobile-row').count());
  console.log('  H', (await p.$$eval('main h1, main h2', es=>es.map(e=>e.innerText.trim()).filter(Boolean))).slice(0,3).join(' | '));
  console.log('  LINKS', (await p.$$eval('main a[href]', es=>[...new Set(es.map(e=>e.getAttribute('href')))])).slice(0,12).join(' '));
  console.log('  BTN', (await p.$$eval('main button', es=>[...new Set(es.map(e=>e.innerText.trim()).filter(Boolean))])).slice(0,15).join(' | '));
}
await b.close();
