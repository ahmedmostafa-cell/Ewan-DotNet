import { test, expect, apiJson, tableRows, stateFile, waitForRateLimit } from '../fixtures';

// SMK — each main provider-portal screen opens for provider1 and shows the store's real data from the .NET API.
test.use({ storageState: stateFile('provider1') });
test.beforeEach(() => waitForRateLimit('provider1'));

test('PP-SMK-01 Home shows the store dashboard from provider/home', async ({ page }) => {
  const { status, body } = await apiJson(page, /\/api\/provider\/home$/, () => page.goto('/'));
  expect(status).toBe(200);
  expect(body.data).toBeTruthy();
  await expect(page.locator('main a[href="/wallet/transactions"]').filter({ visible: true }).first()).toBeVisible();
  await expect(page.locator('main a[href^="/orders?status="]').filter({ visible: true }).first()).toBeVisible();
});

for (const s of [
  { id: 'PP-SMK-02 Orders', route: '/orders', api: /\/api\/provider\/orders\?(.*&)?from_date=/ },
  { id: 'PP-SMK-03 Products', route: '/products', api: /\/api\/v2\/provider\/own_products\?(.*&)?keyword=/ },
]) {
  test(`${s.id} lists the store's rows`, async ({ page }) => {
    const { status, body } = await apiJson(page, s.api, () => page.goto(s.route));
    expect(status).toBe(200);
    expect(body.data.length).toBeGreaterThan(0);
    await expect(tableRows(page).first()).toBeVisible();
  });
}

test('PP-SMK-04 Wallet shows the balance and every movement', async ({ page }) => {
  const [balanceRes, allRes] = await Promise.all([
    page.waitForResponse(r => r.url().includes('/api/provider/wallet_transations')),
    page.waitForResponse(r => r.url().includes('/api/provider/all_transations')),
    page.goto('/wallet/transactions'),
  ]);
  expect(balanceRes.status()).toBe(200);
  const all = await allRes.json();
  const list = Array.isArray(all.data) ? all.data : all.data?.data ?? [];
  await expect(page.locator('[data-wallet-tx]').filter({ visible: true })).toHaveCount(list.length);
});
