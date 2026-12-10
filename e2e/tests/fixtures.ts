import { readFileSync } from 'node:fs';
import { test as base, expect, type Page, type Response } from '@playwright/test';

export const password = (): string => {
  const value = process.env.EWAN_QC_PASSWORD;
  if (!value) throw new Error('Set EWAN_QC_PASSWORD to the seeded demo password (SimulationSeeder.DemoPassword).');
  return value;
};

export const stateFile = (role: string) => `.auth/${role}.json`;

const API = process.env.EWAN_API_URL ?? 'http://127.0.0.1:8000';
const probes: Record<string, { token: string; path: string }> = {};

/** The bearer token a signed-in portal keeps in localStorage (from the setup project's state file). */
export function tokenOf(role: string): string {
  const state = JSON.parse(readFileSync(stateFile(role), 'utf-8'));
  const token = state.origins.flatMap((o: any) => o.localStorage).find((i: any) => /^token_ewan/.test(i.name))?.value?.replace(/^"|"$/g, '');
  if (!token) throw new Error(`No token in ${stateFile(role)}`);
  return token;
}

/** Calls the API directly as a seeded role — only for test set-up / clean-up, never for the checks themselves. */
export async function api(role: string, method: string, path: string, form?: Record<string, string>): Promise<any> {
  const r = await fetch(API + path, {
    method,
    headers: { Authorization: `Bearer ${tokenOf(role)}`, Accept: 'application/json', 'Accept-Language': 'en' },
    body: form ? new URLSearchParams(form) : undefined,
  });
  return { status: r.status, body: await r.json().catch(() => null) };
}

/**
 * The API allows 60 requests a minute per user (Laravel parity; over the limit it answers 403 — finding F312). A portal
 * screen fires about ten calls, so before each test we wait until the signed-in user has head-room again. Without this
 * the suite would report throttling as broken screens.
 */
export async function waitForRateLimit(role: string, minRemaining = 30): Promise<void> {
  probes[role] ??= { token: tokenOf(role), path: role.startsWith('provider') ? '/api/provider/notifications' : '/api/dashboard/profile' };
  const { path } = probes[role];
  const token = tokenOf(role);
  for (let waited = 0; waited <= 70; waited += 5) {
    const r = await fetch(API + path, { headers: { Authorization: `Bearer ${token}`, Accept: 'application/json' } });
    const remaining = Number(r.headers.get('x-ratelimit-remaining') ?? '60');
    if (r.status !== 403 && remaining >= minRemaining) return;
    await new Promise(res => setTimeout(res, 5_000));
  }
}

type Watch = { pageErrors: string[]; serverErrors: string[]; apiCalls: { url: string; status: number }[] };

// Every test records uncaught page errors and API answers; a 5xx or an uncaught error fails the test (smoke rule:
// "no console/network errors"). 4xx answers are recorded and asserted per test where they matter.
export const test = base.extend<{ watch: Watch }>({
  watch: [async ({ page }, use) => {
    const watch: Watch = { pageErrors: [], serverErrors: [], apiCalls: [] };
    page.on('pageerror', e => watch.pageErrors.push(e.message));
    page.on('response', (r: Response) => {
      if (!r.url().includes('/api/')) return;
      watch.apiCalls.push({ url: r.url(), status: r.status() });
      if (r.status() >= 500) watch.serverErrors.push(`${r.status()} ${r.request().method()} ${r.url()}`);
    });
    await use(watch);
    expect(watch.serverErrors, 'API 5xx answers').toEqual([]);
    expect(watch.pageErrors, 'uncaught page errors').toEqual([]);
  }, { auto: true }],
});
export { expect };

/** Waits for the API call whose path (plus query, if the pattern has one) matches and returns its JSON (proves the screen fetched real data). */
export async function apiJson(page: Page, path: RegExp, action: () => Promise<unknown>): Promise<{ status: number; body: any }> {
  const [response] = await Promise.all([
    page.waitForResponse(r => { const u = new URL(r.url()); return path.test(path.source.includes('\\?') ? u.pathname + u.search : u.pathname) && r.request().method() === 'GET'; }),
    action(),
  ]);
  let body: any = null;
  try { body = await response.json(); } catch { /* non-JSON */ }
  return { status: response.status(), body };
}

/** Data rows of the page's list: table rows on desktop, the cards EwDataTable renders on small screens (li.ew-mobile-row). */
export const tableRows = (page: Page) =>
  page.locator('table tbody tr, li.ew-mobile-row').filter({ hasNot: page.locator('.v-data-table-rows-no-data, td[colspan]') }).filter({ visible: true });

/** A datetime-local value `hours` from now as Riyadh wall time (UTC+3, no DST) — the admin forms read it that way. */
export const riyadhDateTime = (hours: number): string =>
  new Date(Date.now() + (hours + 3) * 3_600_000).toISOString().slice(0, 16);

/** A small valid PNG for image fields (generated, no file on disk). */
export const pngFile = (name = 'qc.png') => ({
  name,
  mimeType: 'image/png',
  buffer: Buffer.from('iVBORw0KGgoAAAANSUhEUgAAABAAAAAQCAIAAACQkWg2AAAAF0lEQVR4nGOQqzhBEmIY1TCq4cSw1QAAaGleEBVZUh8AAAAASUVORK5CYII=', 'base64'),
});
