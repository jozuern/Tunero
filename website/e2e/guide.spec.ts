import type { Page } from '@playwright/test';
import { storageKeys } from '../src/lib/storage-keys.ts';
import { test, expect, visit, saved, seen, confirm, nav, plain, sheet, tunero, widget } from './demo.ts';

const watch = 'Watch Tunero fix it';

/**
 * Waits for the first result of the guided fix, looking at every frame: the cursor closes it after little more than a
 * second, and an expect looks only once a second by then, so a key pressed after it could come too late.
 */
async function firstResult(page: Page) {
  await page.waitForFunction(() => document.querySelector('[data-sheet="done"]'), undefined, { timeout: 20_000 });
}

test('with animation effects off, Watch Tunero fix it fixes everything at once and the end card shows', async ({ page }) => {
  await visit(page, { saved: seen });
  await page.getByRole('button', { name: watch }).click();
  await expect(page.getByRole('dialog', { name: 'Tunero is done here.' })).toBeVisible();
  await expect(widget(page)).toContainText('144 Hz');
  const applied = (await saved(page))!.applied;
  expect(applied.map((c) => c.kind)).toEqual(expect.arrayContaining(['finding', 'tweak', 'startup', 'app']));
});

test('Undo all on Changes takes back everything but the removed apps', async ({ page }) => {
  await visit(page, { saved: seen });
  await page.getByRole('button', { name: watch }).click();
  await page.getByRole('dialog', { name: 'Tunero is done here.' }).getByRole('button', { name: 'Close' }).click();
  // The guided fix left Tunero open.
  await nav(page, 'changes').click();
  await tunero(page).getByRole('button', { name: 'Undo all' }).click();
  await confirm(page);
  await expect(widget(page)).toContainText('60 Hz');
  const applied = (await saved(page))!.applied;
  expect(applied.length).toBeGreaterThan(0);
  expect(applied.every((c) => c.kind === 'app')).toBe(true);
});

test('a key of the visitor stops the guided fix where it is', async ({ page }) => {
  await visit(page, { motion: 'on', saved: seen });
  await page.getByRole('button', { name: watch }).click();
  // What the visitor saw confirmed runs to its end, as in the app; the next step must not start.
  await firstResult(page);
  await page.keyboard.press('Shift');
  await expect(page.locator('.guide-cursor')).toHaveCount(0);
  const taken = (await saved(page))!.applied.length;
  // A press that was under way when the visitor took over must not click after all.
  await page.waitForTimeout(3000);
  expect((await saved(page))!.applied.length).toBe(taken);
});

test('Esc takes over the guided fix without closing anything; the next ones close the result, then Tunero', async ({ page }) => {
  await visit(page, { motion: 'on', saved: seen });
  await page.getByRole('button', { name: watch }).click();
  await firstResult(page);
  await page.keyboard.press('Escape');
  await expect(page.locator('.guide-cursor')).toHaveCount(0);
  await expect(sheet(page)).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(sheet(page)).toHaveCount(0);
  await expect(tunero(page)).toBeVisible();
  // The focus went back into the window, so the next Esc reaches it.
  await page.keyboard.press('Escape');
  await expect(tunero(page)).toBeHidden();
});

/** A PC with everything fixed but one app: the guided fix has one click left, then goes back to Overview. */
async function almostFixed(page: Page) {
  await visit(page, { saved: seen });
  await page.getByRole('button', { name: watch }).click();
  await expect(page.getByRole('dialog', { name: 'Tunero is done here.' })).toBeVisible();
  await page.evaluate((keys) => {
    const state = JSON.parse(sessionStorage.getItem(keys.demo)!);
    const last = state.applied.findLastIndex((change: { kind: string }) => change.kind === 'app');
    state.applied.splice(last, 1);
    sessionStorage.setItem(keys.demo, JSON.stringify({ ...state, window: null }));
    localStorage.setItem(keys.motion, 'on');
  }, storageKeys);
  await page.reload();
  await page.getByRole('button', { name: watch }).click();
}

test('a visitor who takes over during the last step of the guided fix stays on the page', async ({ page }) => {
  await almostFixed(page);
  await expect(page.locator('.guiding .step')).toBeVisible();
  // The caption's step goes when the last change is made and the cursor heads for Overview: less than a second is left.
  await page.waitForFunction(() => document.querySelector('.guide-cursor') && !document.querySelector('.guiding .step'));
  await page.keyboard.press('Shift');
  await expect(page.locator('.guide-cursor')).toHaveCount(0);
  await expect(nav(page, 'apps')).toHaveAttribute('aria-current', 'page');
});

test('closing the end card after the guided fix gives the focus to Tunero, not to the page', async ({ page }) => {
  await almostFixed(page);
  const end = page.getByRole('dialog', { name: 'Tunero is done here.' });
  await expect(end.getByRole('link', { name: /Install/ })).toBeFocused({ timeout: 20_000 });
  await page.keyboard.press('Escape');
  await expect(end).toHaveCount(0);
  await expect.poll(() => page.evaluate(() => document.activeElement?.closest('[data-window]')?.getAttribute('data-window') ?? null)).toBe('tunero');
  await page.keyboard.press('Escape');
  await expect(tunero(page)).toBeHidden();
});

test.describe('on a screen with room for the notifications beside a window', () => {
  test.use({ viewport: { width: 1600, height: 1000 } });

  test('a notification switched off and right on again comes back visible', async ({ page }) => {
    // The shatter marks what it bursts as invisible; a notification that comes back before its leaving transition ended
    // is the same element, and it kept the mark once.
    // The page's timers wait for the test: on their own, the next notification pushes the tips out 4.5 s after the
    // start, and a slow runner reached the check after that. The leaving transition runs on real time all the same.
    await page.clock.install({ time: 0 });
    // Ahead of the clock, which runs from its start on: on a busy computer it is past 0 already, and no clock goes back.
    await page.clock.pauseAt(60_000);
    await visit(page, { motion: 'on', saved: { ...seen, scanned: true, window: 'tunero' } });
    const tips = page.locator('.toasts [data-effect~="tips-toasts"]');
    // The arrival: three notifications by 1.6 s, the tips first. A jump, not runFor: that would draw every frame of the
    // wallpaper in between, about 20 s of SwiftShader.
    await page.clock.fastForward(2000);
    await expect(tips).toBeVisible();
    await nav(page, 'tweaks').click();
    await tunero(page).locator('[data-auto="set:ads"]').click();
    const toggle = tunero(page).getByRole('switch', { name: plain('privacy.suggestionsOff') });
    // By keyboard: the notifications lie over the right side of the list.
    await toggle.focus();
    await page.keyboard.press('Space');
    await expect(sheet(page).locator('[data-auto="sheet:go"]')).toBeFocused();
    await page.keyboard.press('Space');
    await expect(sheet(page)).toHaveAttribute('data-sheet', 'running');
    await page.clock.fastForward(500);
    await sheet(page).getByRole('button', { name: /^Undo/ }).press('Enter');
    await page.waitForTimeout(1000);
    await expect(tips).toBeVisible();
    await expect(tips).not.toHaveAttribute('data-shattered');
  });
});

test('the before and after comparison only shows: it changes nothing', async ({ page }) => {
  await visit(page, { saved: seen });
  await page.getByRole('button', { name: 'Compare before and after' }).click();
  const divider = page.getByRole('slider');
  await expect(divider).toBeFocused();
  await divider.press('ArrowLeft');
  await divider.press('ArrowRight');
  const box = (await divider.boundingBox())!;
  await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2);
  await page.mouse.down();
  await page.mouse.move(200, box.y + box.height / 2, { steps: 5 });
  await page.mouse.up();
  await page.keyboard.press('Escape');
  await expect(divider).toBeHidden();
  // The link that opened it is back, and the focus with it, not on the page where the next Tab starts all over.
  await expect(page.locator('.hero .link')).toBeFocused();
  await expect(widget(page)).toContainText('60 Hz');
  expect((await saved(page))?.applied ?? []).toEqual([]);
});

test('Esc out of the comparison gives the focus to the link that opened it, also while it fades out', async ({ page }) => {
  // Its two sides draw a Start of their own; they stay for the fade and must not answer the same Esc.
  await visit(page, { motion: 'on', saved: seen });
  await page.getByRole('button', { name: 'Compare before and after' }).click();
  await expect(page.getByRole('slider')).toBeFocused();
  await page.keyboard.press('Escape');
  await expect(page.locator('.compare')).toHaveCount(0);
  await expect(page.locator('.hero .link')).toBeFocused();
});

test('behind the comparison nothing on the desktop takes the keyboard focus', async ({ page }) => {
  await visit(page, { saved: seen });
  await page.getByRole('button', { name: 'Compare before and after' }).click();
  await expect(page.getByRole('slider')).toBeFocused();
  for (let i = 0; i < 12; i++) {
    await page.keyboard.press('Tab');
    expect(await page.evaluate(() => document.activeElement?.closest('.icons, .site')?.className ?? null), `after ${i + 1} tabs`).toBeNull();
  }
});

test('the comparison keeps its share of the picture when the browser window changes size', async ({ page }) => {
  await visit(page, { saved: seen });
  await page.getByRole('button', { name: 'Compare before and after' }).click();
  const divider = page.getByRole('slider');
  await expect(divider).toHaveAttribute('aria-valuenow', '62');
  for (const width of [920, 1900]) {
    await page.setViewportSize({ width, height: 900 });
    // The wallpaper splits at a share of the width (its shader scales), so the line has to keep the same share.
    await expect.poll(async () => { const box = (await divider.boundingBox())!; return Math.round(((box.x + box.width / 2) / width) * 100); }).toBe(62);
    await expect(divider).toHaveAttribute('aria-valuenow', '62');
  }
});
