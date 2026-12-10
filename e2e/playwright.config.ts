import { defineConfig, devices } from '@playwright/test';

// Browser end-to-end checks of the two Vue portals against a local .NET API (docs/qc/e2e/README.md).
// URLs come from env so the suite runs against any stack; credentials only from EWAN_QC_PASSWORD.
export const ADMIN_URL = process.env.EWAN_ADMIN_URL ?? 'http://127.0.0.1:5173';
export const PROVIDER_URL = process.env.EWAN_PROVIDER_URL ?? 'http://127.0.0.1:5174';
export const API_URL = process.env.EWAN_API_URL ?? 'http://127.0.0.1:8000';

const desktop = { ...devices['Desktop Chrome'], viewport: { width: 1440, height: 900 } };
const mobile = { ...devices['Pixel 7'] };

export default defineConfig({
  testDir: './tests',
  timeout: 60_000,
  expect: { timeout: 15_000 },
  fullyParallel: false,
  workers: 1, // one user, one rate-limit budget (see waitForRateLimit)
  retries: 0,
  reporter: [['list'], ['html', { open: 'never' }], ['json', { outputFile: 'test-results/results.json' }]],
  use: { trace: 'retain-on-failure', screenshot: 'only-on-failure', locale: 'ar' },
  projects: [
    { name: 'setup', testMatch: /auth\.setup\.ts/, use: desktop },
    { name: 'admin', testMatch: /admin\/.*\.spec\.ts/, dependencies: ['setup'], use: { ...desktop, baseURL: ADMIN_URL } },
    { name: 'provider', testMatch: /provider\/.*\.spec\.ts/, dependencies: ['setup'], use: { ...desktop, baseURL: PROVIDER_URL } },
    { name: 'admin-mobile', testMatch: /admin\/smoke\.spec\.ts/, dependencies: ['setup'], use: { ...mobile, baseURL: ADMIN_URL } },
    { name: 'provider-mobile', testMatch: /provider\/smoke\.spec\.ts/, dependencies: ['setup'], use: { ...mobile, baseURL: PROVIDER_URL } },
  ],
});
