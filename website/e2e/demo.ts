// What the browser tests share: a test that fails on any error in the page, and a visit to the demo desktop with the
// visitor's choices and a saved session set up before the page's own scripts run.
import { test as base, expect, type Page } from '@playwright/test';
import { appString, plainText, symptom } from '../src/lib/repo.ts';
import { storageKeys } from '../src/lib/storage-keys.ts';

export { expect, appString, symptom };

/** The everyday name of a tweak or a finding's change, from the catalog: the app may reword it at any time. */
export const plain = (id: string) => plainText(id, 'en').title;

export interface Saved {
  applied: { kind: string; id: string }[];
  scanned: boolean;
  bootSeen: boolean;
  window: string | null;
  /** The simple view, unless it says 'full'. */
  view?: string;
}

export const test = base.extend<{ pageErrors: string[] }>({
  pageErrors: [
    async ({ page }, use) => {
      const errors: string[] = [];
      page.on('pageerror', (error) => errors.push(error.message));
      await use(errors);
      expect(errors, 'errors in the page').toEqual([]);
    },
    { auto: true },
  ],
});

/**
 * Opens the home page as a visitor with animation effects on or off and, if given, a session saved before. Both are set
 * once per tab, before the first visit's scripts, so a reload or a language switch keeps what the page changed since.
 */
export async function visit(page: Page, { motion = 'off', saved, path = '/' }: { motion?: 'on' | 'off'; saved?: Saved; path?: string } = {}) {
  await page.addInitScript(
    ([keys, motion, saved]) => {
      if (sessionStorage.getItem('e2e-prepared')) return;
      sessionStorage.setItem('e2e-prepared', '1');
      localStorage.setItem(keys.motion, motion);
      if (saved) sessionStorage.setItem(keys.demo, saved);
    },
    [storageKeys, motion, saved ? JSON.stringify(saved) : null] as const,
  );
  await page.goto(path);
  await expect(page.locator('.desktop.ready')).toBeAttached();
}

/** The session the page saved, as the next visit reads it. */
export function saved(page: Page): Promise<Saved | null> {
  return page.evaluate((key) => JSON.parse(sessionStorage.getItem(key) ?? 'null'), storageKeys.demo);
}

/** A session that saw the boot, with nothing changed: the desktop at once, as on a reload. */
export const seen: Saved = { applied: [], scanned: false, bootSeen: true, window: null };

export const widget = (page: Page) => page.getByRole('complementary', { name: 'This PC' });
export const tunero = (page: Page) => page.getByRole('dialog', { name: 'Tunero' });
export const nav = (page: Page, name: string) => tunero(page).locator(`[data-nav="${name}"]`);

/** The window over Tunero that asks before a change, and later shows what came of it. */
export const sheet = (page: Page) => page.locator('[data-sheet]');

/** Says yes to the window that asks, and closes the result it shows. */
export async function confirm(page: Page) {
  await expect(sheet(page)).toHaveAttribute('data-sheet', 'ask');
  await sheet(page).locator('[data-auto="sheet:go"]').click();
  await expect(sheet(page)).toHaveAttribute('data-sheet', 'done', { timeout: 20_000 });
  await sheet(page).getByRole('button', { name: 'Done' }).click();
  await expect(sheet(page)).toHaveCount(0);
}

/** Lets Tunero improve what the scan found, from the Overview. */
export async function improve(page: Page) {
  await tunero(page).getByRole('button', { name: /^Improve \d settings$/ }).click();
  await confirm(page);
}

/** Opens Tunero from the desktop, which scans by itself; with animation effects off that is done at once. */
export async function scan(page: Page) {
  await page.getByRole('button', { name: 'Fix it yourself' }).click();
  await expect(tunero(page).getByRole('button', { name: 'Scan again' })).toBeVisible({ timeout: 20_000 });
}
