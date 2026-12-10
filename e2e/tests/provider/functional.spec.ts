import { test, expect, apiJson, tableRows, stateFile, waitForRateLimit, api, password } from '../fixtures';

test.describe('provider1', () => {
  test.use({ storageState: stateFile('provider1') });
  test.beforeEach(() => waitForRateLimit('provider1'));

  test('PP-FN-01 Orders: the "pending" card lists only pending orders', async ({ page }) => {
    await page.goto('/orders');
    await expect(tableRows(page).first()).toBeVisible();
    const { body } = await apiJson(page, /\/api\/provider\/orders\?(.*&)?status=pending&(.*&)?from_date=|\/api\/provider\/orders\?from_date=.*status=pending/, () => page.locator('a[href="/orders?status=pending"]').first().click());
    expect(new Set(body.data.map((o: any) => o.status))).toEqual(new Set(['pending']));
    await expect(page).toHaveURL(/status=pending/);
  });

  test('PP-FN-02 Orders: an order opens its details for the store', async ({ page }) => {
    await page.goto('/orders');
    const link = page.locator('a[href*="/orders/show/"]').filter({ visible: true }).first();
    await expect(link).toBeVisible();
    const id = (await link.getAttribute('href'))!.split('/').pop();
    const { status } = await apiJson(page, new RegExp(`/api/provider/orders/${id}$`), () => link.click());
    expect(status).toBe(200);
    await expect(page).toHaveURL(new RegExp(`/orders/show/${id}$`));
  });

  test('PP-FN-03 Withdrawal: an empty request is refused on the form and nothing is sent', async ({ page }) => {
    await page.goto('/wallet/withdrawals-form');
    let posted = false;
    page.on('request', r => { if (r.method() === 'POST' && r.url().includes('/withdrawals')) posted = true; });
    await page.getByRole('button', { name: 'إرسال الطلب' }).click();
    await expect(page.locator('#amount').locator('xpath=ancestor::*[contains(@class,"field") or contains(@class,"input")][1]')).toContainText(/مطلوب|required/i);
    expect(posted).toBe(false);
  });

  test('PP-FN-04 Withdrawal: a valid request is sent, staff see it, a second one is refused while it is pending', async ({ page }) => {
    // Clean start: staff reject any pending request of this provider (re-runnable on the same database).
    const pending = await api('superadmin', 'GET', '/api/dashboard/withdrawals?status=pending');
    for (const w of pending.body.data.filter((x: any) => /provider1|510001000/.test(JSON.stringify(x.user ?? x)))) {
      await api('superadmin', 'POST', `/api/dashboard/change_status/${w.id}`, { status: 'rejected', rejected_reason: 'QC clean-up' });
    }
    const fill = async () => {
      await page.goto('/wallet/withdrawals-form');
      await page.locator('#amount').fill('1');
      await page.locator('#bank_name').fill('QC Bank');
      await page.locator('#account_number').fill('1234567890');
      await page.locator('#iban').fill('SA0380000000608010167519');
      const [res] = await Promise.all([
        page.waitForResponse(r => r.request().method() === 'POST' && /\/api\/provider\/withdrawals$/.test(new URL(r.url()).pathname)),
        page.getByRole('button', { name: 'إرسال الطلب' }).click(),
      ]);
      return res;
    };
    const first = await fill();
    expect([200, 201], await first.text()).toContain(first.status());
    const staff = await api('superadmin', 'GET', '/api/dashboard/withdrawals?status=pending');
    expect(staff.body.data.length).toBeGreaterThan(0);
    const second = await fill();
    expect(second.status()).toBe(422);
    await expect(page.locator('body')).toContainText(/طلب|request/i);
  });

  test('PP-FN-05 Language: English turns the portal left-to-right', async ({ page }) => {
    await page.goto('/orders');
    await expect(page.locator('body')).toHaveAttribute('dir', 'rtl');
    await page.locator('button', { hasText: 'English' }).click();
    await expect(page.locator('body')).not.toHaveAttribute('dir', 'rtl');
    await expect(page.getByRole('heading', { name: 'Orders' }).first()).toBeVisible();
  });

  test('PP-FN-06 Withdrawal decision notice opens the requests list (FE-43)', async ({ page }) => {
    test.fail(true, 'Known front-end gap FE-43 / FE-47: no "My withdrawal requests" list in the provider portal.');
    await page.goto('/wallet/transactions');
    // The wallet links only to the request form (/wallet/withdrawals-form); a list of own requests would be another route.
    await expect(page.locator('a[href*="withdrawals"]:not([href$="withdrawals-form"])').first()).toBeVisible({ timeout: 5_000 });
  });
});

test('PP-FN-07 Provider sign-in: a wrong password is refused and the page stays on sign-in', async ({ page }) => {
  await page.goto('/auth/login');
  await page.locator('#headlessui-menu-button-v-0').click();
  await page.locator('button', { hasText: '+ 966' }).first().click();
  await page.locator('#phoneNumber').fill('510001000');
  await page.locator('input[type=password]').fill(password() + 'x');
  const [res] = await Promise.all([
    page.waitForResponse(r => r.url().includes('/api/provider/login')),
    page.locator('button[type=submit]').click(),
  ]);
  expect(res.status()).toBeGreaterThanOrEqual(400);
  await expect(page).toHaveURL(/\/auth\/login/);
});
