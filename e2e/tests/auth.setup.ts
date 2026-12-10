import { test as setup, expect } from '@playwright/test';
import { ADMIN_URL, PROVIDER_URL } from '../playwright.config';
import { password, stateFile } from './fixtures';

for (const role of ['superadmin', 'accountant']) {
  setup(`sign in to the admin as ${role}`, async ({ page }) => {
    await page.goto(`${ADMIN_URL}/auth/login`);
    await page.locator('#email').fill(`${role}@ewan.test`);
    await page.locator('input[type=password]').fill(password());
    await page.locator('button[type=submit]').click();
    await expect(page).not.toHaveURL(/\/auth\/login/);
    await page.context().storageState({ path: stateFile(role) });
  });
}

setup('sign in to the provider portal as provider1', async ({ page }) => {
  await page.goto(`${PROVIDER_URL}/auth/login`);
  await page.locator('#headlessui-menu-button-v-0').click();
  await page.getByRole('menuitem', { name: '+ 966' }).or(page.locator('button', { hasText: '+ 966' })).first().click();
  await page.locator('#phoneNumber').fill('510001000');
  await page.locator('input[type=password]').fill(password());
  await page.locator('button[type=submit]').click();
  await expect(page).not.toHaveURL(/\/auth\/login/);
  await page.context().storageState({ path: stateFile('provider1') });
});
