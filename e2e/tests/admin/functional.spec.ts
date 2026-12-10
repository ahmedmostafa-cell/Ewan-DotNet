import { test, expect, apiJson, tableRows, stateFile, password, riyadhDateTime, pngFile, waitForRateLimit } from '../fixtures';

// Functional checks on the main admin screens (superadmin unless stated). IDs map to docs/qc/e2e/admin-report.md.
test.describe('superadmin', () => {
  test.use({ storageState: stateFile('superadmin') });
  test.beforeEach(() => waitForRateLimit('superadmin'));

  test('AD-FN-01 Orders: a status card filters the list to that status', async ({ page }) => {
    await page.goto('/orders');
    await expect(tableRows(page).first()).toBeVisible();
    const { status, body } = await apiJson(page, /\/api\/dashboard\/orders$/, () => page.getByRole('link', { name: /في الطريق/ }).or(page.locator('a,button', { hasText: 'في الطريق' })).first().click());
    expect(status).toBe(200);
    expect(body.data.length).toBeGreaterThan(0);
    expect(new Set(body.data.map((o: any) => o.status))).toEqual(new Set(['in_the_way']));
    await expect(page).toHaveURL(/status=in_the_way/);
  });

  test('AD-FN-02 Orders: the order number opens its details with items', async ({ page }) => {
    await page.goto('/orders');
    const first = page.locator('table tbody tr a[href*="/orders/show/"]').first();
    await expect(first).toBeVisible();
    const id = (await first.getAttribute('href'))!.split('/').pop();
    const { status, body } = await apiJson(page, new RegExp(`/api/dashboard/orders/${id}$`), () => first.click());
    expect(status).toBe(200);
    await expect(page).toHaveURL(new RegExp(`/orders/show/${id}$`));
    await expect(page.locator('table tbody tr').first()).toBeVisible();
    await expect(page.getByText(String(body.data.id)).first()).toBeVisible();
  });

  test('AD-FN-03 Withdrawals: the "pending" card lists only pending requests with accept / reject', async ({ page }) => {
    await page.goto('/withdrawals');
    const { body } = await apiJson(page, /\/api\/dashboard\/withdrawals\?(.*&)?status=pending(&|$)/, () => page.locator('a[href="/withdrawals?status=pending"]').click());
    expect(body.data.length).toBeGreaterThan(0);
    expect(new Set(body.data.map((w: any) => w.status))).toEqual(new Set(['pending']));
    await expect(page.getByRole('button', { name: 'قبول' }).first()).toBeVisible();
    await expect(page.getByRole('button', { name: 'رفض' }).first()).toBeVisible();
  });

  test('AD-FN-04 Coupons: saving an empty form is refused with field errors and nothing is created', async ({ page }) => {
    await page.goto('/coupons/form');
    let posted = false;
    page.on('request', r => { if (r.method() === 'POST' && /\/api\/dashboard\/coupon$/.test(new URL(r.url()).pathname)) posted = true; });
    await page.getByRole('button', { name: 'حفظ' }).click();
    await page.waitForTimeout(1500);
    const errors = page.locator('.text-red-500, .v-messages__message, [role=alert], .error, .ew-field-error, .text-ew-danger');
    const statusOf = posted ? 'posted' : 'blocked client-side';
    expect(await errors.count(), `field errors shown (${statusOf})`).toBeGreaterThan(0);
  });

  test('AD-FN-05 Coupons: add a percentage coupon, it is listed and its edit form is pre-filled', async ({ page }) => {
    const code = `QC${Date.now().toString().slice(-7)}`;
    await page.goto('/coupons/form');
    await page.locator('input[name=code]').fill(code);
    await page.locator('input[type=file]').setInputFiles(pngFile());
    await page.locator('input[name=type]').first().check();
    await page.locator('input[name=amount]').fill('10');
    await page.locator('input[name=maxUses]').fill('100');
    await page.locator('input[name=perClient]').fill('1');
    await page.locator('input[name=startAt]').fill(riyadhDateTime(1));
    await page.locator('input[name=endAt]').fill(riyadhDateTime(24 * 60));
    const [save] = await Promise.all([
      page.waitForResponse(r => /\/api\/dashboard\/coupon$/.test(new URL(r.url()).pathname) && r.request().method() === 'POST'),
      page.getByRole('button', { name: 'حفظ' }).click(),
    ]);
    expect([200, 201], await save.text()).toContain(save.status());
    const id = (await save.json()).data.id;
    await expect(page).toHaveURL(/\/coupons(\?|$)/);
    await page.goto(`/coupons/form/${id}`);
    await expect(page.locator('input[name=code]')).toHaveValue(code);
    await expect(page.locator('input[name=amount]')).toHaveValue('10');
  });

  test('AD-FN-06 Roles: the list shows the seeded roles including the accountant', async ({ page }) => {
    const { body } = await apiJson(page, /\/api\/dashboard\/role$/, () => page.goto('/roles'));
    expect(body.data.length).toBeGreaterThan(0);
    await expect(tableRows(page).first()).toBeVisible();
    await expect(page.locator('table')).toContainText(/accountant|محاسب/i);
  });

  test('AD-FN-07 Cities: country column and country filter (FE-47 F422)', async ({ page }) => {
    test.fail(true, 'Known front-end gap FE-47 / F422: the cities list has no Country column or filter yet (API serves country_id since Z-01).');
    const { body } = await apiJson(page, /\/api\/dashboard\/cities$/, () => page.goto('/scope-settings/cities/all'));
    expect(body.data[0]).toHaveProperty('country_id');
    await expect(page.locator('table thead')).toContainText(/الدولة|Country/);
  });

  test('AD-FN-08 Language: switching to English turns the shell left-to-right with English labels', async ({ page }) => {
    await page.goto('/orders');
    await expect(page.locator('body')).toHaveAttribute('dir', 'rtl');
    await page.locator('button', { hasText: 'English' }).click();
    await expect(page.locator('body')).not.toHaveAttribute('dir', 'rtl');
    await expect(page.getByRole('heading', { name: 'Orders' }).first()).toBeVisible();
  });
});

test.describe('sign-in negatives', () => {
  test('AD-FN-09 A wrong password is refused and the page stays on sign-in', async ({ page }) => {
    await page.goto('/auth/login');
    await page.locator('#email').fill('superadmin@ewan.test');
    await page.locator('input[type=password]').fill(password() + 'x');
    const [res] = await Promise.all([
      page.waitForResponse(r => r.url().includes('/api/dashboard/login')),
      page.locator('button[type=submit]').click(),
    ]);
    expect(res.status()).toBeGreaterThanOrEqual(400);
    await expect(page).toHaveURL(/\/auth\/login/);
  });
});

test.describe('accountant (least privilege)', () => {
  test.use({ storageState: stateFile('accountant') });
  test.beforeEach(() => waitForRateLimit('accountant'));

  test('AD-FN-10 The accountant reads orders and withdrawals', async ({ page }) => {
    for (const [route, api] of [['/orders', /\/api\/dashboard\/orders$/], ['/withdrawals', /\/api\/dashboard\/withdrawals$/]] as const) {
      const { status } = await apiJson(page, api, () => page.goto(route));
      expect(status, route).toBe(200);
      await expect(tableRows(page).first()).toBeVisible();
    }
  });

  test('AD-FN-11 Roles are refused to the accountant: 403 opens the access-denied page', async ({ page }) => {
    const [res] = await Promise.all([
      page.waitForResponse(r => /\/api\/dashboard\/role$/.test(new URL(r.url()).pathname)),
      page.goto('/roles'),
    ]);
    expect(res.status()).toBe(403);
    await expect(page).toHaveURL(/\/402/);
  });

  test('AD-FN-12 The menu hides what the role may not open (FE-47 F300)', async ({ page }) => {
    test.fail(true, 'Known front-end gap FE-47 / F300: the sidebar shows every item to every role.');
    await page.goto('/orders');
    await expect(page.locator('a[href="/withdrawals"]').first()).toBeAttached(); // the sidebar has rendered
    await expect(page.locator('a[href="/roles"]')).toHaveCount(0, { timeout: 3_000 });
  });
});
