import { test, expect, apiJson, tableRows, stateFile, waitForRateLimit } from '../fixtures';

// SMK — each main admin screen opens for the superadmin, fetches its data from the .NET API (200) and shows real rows.
test.use({ storageState: stateFile('superadmin') });
test.beforeEach(() => waitForRateLimit('superadmin'));

const screens: { id: string; route: string; api: RegExp; rows: boolean }[] = [
  { id: 'AD-SMK-01 Home', route: '/', api: /\/api\/dashboard\/(home|statistics|home_statistics)/, rows: false },
  { id: 'AD-SMK-02 Orders', route: '/orders', api: /\/api\/dashboard\/orders$/, rows: true },
  { id: 'AD-SMK-03 Withdrawals', route: '/withdrawals', api: /\/api\/dashboard\/withdrawals$/, rows: true },
  { id: 'AD-SMK-04 Coupons', route: '/coupons', api: /\/api\/dashboard\/coupon$/, rows: true },
  { id: 'AD-SMK-05 Roles', route: '/roles', api: /\/api\/dashboard\/role$/, rows: true },
  { id: 'AD-SMK-06 Cities', route: '/scope-settings/cities/all', api: /\/api\/dashboard\/cities$/, rows: true },
];

for (const s of screens) {
  test(`${s.id} opens with real data`, async ({ page }) => {
    const { status, body } = await apiJson(page, s.api, () => page.goto(s.route));
    expect(status).toBe(200);
    expect(page.url()).not.toMatch(/\/40[23]|\/auth\/login/);
    if (s.rows) {
      expect(Array.isArray(body?.data) ? body.data.length : 0, 'API rows').toBeGreaterThan(0);
      await expect(tableRows(page).first()).toBeVisible();
    }
  });
}
