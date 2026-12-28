import type { Page } from '@playwright/test';
import { test, expect, visit, seen, tunero, nav, appString } from './demo.ts';

const taskbarHeight = 48;
const order = ['trust', 'notepad', 'settings', 'tunero'] as const;

/** Every caption button of every open window can be reached: on screen and above the taskbar. */
async function captionsInReach(page: Page) {
  const viewport = page.viewportSize()!;
  for (const button of await page.locator('.window .caption button').all()) {
    const box = (await button.boundingBox())!;
    expect(box.x, `${await button.getAttribute('aria-label')}`).toBeGreaterThanOrEqual(0);
    expect(box.y).toBeGreaterThanOrEqual(0);
    expect(box.x + box.width).toBeLessThanOrEqual(viewport.width);
    expect(box.y + box.height).toBeLessThanOrEqual(viewport.height - taskbarHeight);
  }
}

test.describe('on a 1024 x 768 screen', () => {
  test.use({ viewport: { width: 1024, height: 768 } });

  for (const ids of [order, [...order].reverse()]) {
    test(`every window keeps its caption buttons in reach, opened as ${ids.join(', ')}`, async ({ page }) => {
      // Tunero's were off screen here once, opened after the others.
      await visit(page, { saved: seen });
      for (const id of ids) await page.locator(`[data-taskbar="${id}"]`).click();
      await expect(page.locator('.window')).toHaveCount(4);
      await captionsInReach(page);
    });
  }
});

test('a window that opens takes the focus; Esc closes it and gives the focus back', async ({ page }) => {
  await visit(page, { saved: seen });
  const icon = page.locator('.icons').getByRole('button', { name: 'Changelog' });
  await icon.click();
  const notepad = page.getByRole('dialog', { name: 'Changelog' });
  await expect(notepad).toBeFocused();
  await page.keyboard.press('Escape');
  await expect(notepad).toBeHidden();
  await expect(icon).toBeFocused();
});

test('a window whose opener is gone gives the focus to the window behind it, else to its taskbar button, never to the page', async ({ page }) => {
  await visit(page, { saved: seen });
  // The headline with its button leaves while a window is open and comes back as new elements.
  await page.getByRole('button', { name: 'Fix it yourself' }).click();
  await expect(tunero(page)).toBeFocused();
  await page.keyboard.press('Escape');
  await expect(tunero(page)).toBeHidden();
  await expect(page.locator('[data-taskbar="tunero"]')).toBeFocused();

  // A tile in Start leaves with Start; here another window is open behind the new one.
  await page.locator('[data-taskbar="notepad"]').click();
  await page.locator('[data-anchor="start"]').click();
  await page.getByRole('dialog', { name: 'Start' }).getByRole('button', { name: 'Settings' }).click();
  await expect(page.locator('[data-window="settings"]')).toBeFocused();
  await page.keyboard.press('Escape');
  await expect(page.locator('[data-window="notepad"]')).toBeFocused();
  await page.keyboard.press('Escape');
  await expect(page.locator('.window')).toHaveCount(0);
});

test('a window restored from the last visit gives the focus to its taskbar button when it closes', async ({ page }) => {
  await visit(page, { saved: { ...seen, window: 'notepad' } });
  await expect(page.locator('[data-window="notepad"]')).toBeFocused();
  await page.keyboard.press('Escape');
  await expect(page.locator('[data-taskbar="notepad"]')).toBeFocused();
});

test('Close details gives the focus back to the tweak, so Esc still closes Tunero', async ({ page }) => {
  await visit(page, { saved: { ...seen, scanned: true, window: 'tunero', view: 'full' } });
  await nav(page, 'tweaks').click();
  const pick = tunero(page).locator('.tweak .pick').first();
  await pick.click();
  await tunero(page).getByRole('button', { name: 'Close details' }).filter({ visible: true }).focus();
  await page.keyboard.press('Enter');
  await expect(tunero(page).locator('.tweak.selected')).toHaveCount(0);
  await expect(pick).toBeFocused();
  await page.keyboard.press('Escape');
  await expect(tunero(page)).toBeHidden();
});

test('Start opens with an empty search every time', async ({ page }) => {
  await visit(page, { saved: seen });
  const start = page.locator('[data-anchor="start"]');
  await start.click();
  await page.getByRole('searchbox').fill('legal');
  await expect(page.locator('.results')).toBeVisible();
  await page.keyboard.press('Escape');
  await start.click();
  await expect(page.getByRole('searchbox')).toHaveValue('');
  await expect(page.locator('.results')).toHaveCount(0);
});

test('a screen reader hears that the scan runs and what it found, not every part it reads', async ({ page }) => {
  // Every text the status had, from the start on: on a slow computer the scan is over before a test can look at it.
  await page.addInitScript(() => {
    const said: string[] = ((window as unknown as { said: string[] }).said = []);
    new MutationObserver(() => {
      const text = document.querySelector('.scan-status')?.textContent ?? '';
      if (text && said.at(-1) !== text) said.push(text);
    }).observe(document, { childList: true, characterData: true, subtree: true });
  });
  await visit(page, { motion: 'on', saved: { ...seen, window: 'tunero' } });
  const status = tunero(page).locator('.scan-status');
  await expect(status).toHaveAttribute('role', 'status');
  // The scan starts with the window, and again on demand: the text arrives in a status that is already there.
  const verdict = tunero(page).locator('.verdict');
  await expect(verdict).toBeVisible({ timeout: 20_000 });
  const result = (await verdict.textContent())!;
  await expect(status).toHaveText(result);
  expect(await page.evaluate(() => (window as unknown as { said: string[] }).said)).toEqual([appString('Scan_Running', 'en'), result]);
  // The parts running by are for the eye only; the second scan is looked at from its first moment.
  await page.evaluate(() => {
    const seen: boolean[] = ((window as unknown as { hidden: boolean[] }).hidden = []);
    new MutationObserver(() => {
      const line = document.querySelector('.probe');
      if (line) seen.push(line.closest('[aria-live], [role="status"]') === null && line.getAttribute('aria-hidden') === 'true');
    }).observe(document, { childList: true, characterData: true, subtree: true });
  });
  await tunero(page).getByRole('button', { name: appString('Scan_Again', 'en') }).click();
  await expect.poll(() => page.evaluate(() => (window as unknown as { hidden: boolean[] }).hidden.length)).toBeGreaterThan(0);
  expect(await page.evaluate(() => (window as unknown as { hidden: boolean[] }).hidden.every(Boolean))).toBe(true);
});

test('a taskbar button opens its window, minimizes it when in front, and brings it back with the focus', async ({ page }) => {
  await visit(page, { saved: seen });
  const button = page.locator('[data-taskbar="notepad"]');
  const notepad = page.locator('[data-window="notepad"]');
  await button.click();
  await expect(notepad).toBeFocused();
  await button.click();
  await expect(notepad).toHaveClass(/\bminimized\b/);
  // The focus goes to the taskbar button, not to the page, where Esc and a screen reader would find nothing.
  await expect(button).toBeFocused();
  await button.click();
  await expect(notepad).not.toHaveClass(/\bminimized\b/);
  await expect(notepad).toBeFocused();
});

test('a window behind comes to the front from the taskbar, with the focus', async ({ page }) => {
  await visit(page, { saved: seen });
  await page.locator('[data-taskbar="notepad"]').click();
  await page.locator('[data-taskbar="settings"]').click();
  await expect(page.locator('[data-window="settings"]')).toHaveClass(/\bfocused\b/);
  await page.locator('[data-taskbar="notepad"]').click();
  const notepad = page.locator('[data-window="notepad"]');
  await expect(notepad).toHaveClass(/\bfocused\b/);
  await expect(notepad).toBeFocused();
  await expect(page.locator('[data-window="settings"]')).toBeVisible();
});

test('open windows move back in reach when the browser window gets smaller', async ({ page }) => {
  await page.setViewportSize({ width: 1600, height: 1000 });
  await visit(page, { saved: seen });
  for (const id of order) await page.locator(`[data-taskbar="${id}"]`).click();
  await page.setViewportSize({ width: 1024, height: 700 });
  await expect(async () => captionsInReach(page)).toPass();
});

test('narrower than 1180 px the taskbar search, and narrower than 900 px the rail in Tunero, keep their names', async ({ page }) => {
  // Their labels go out of sight there, and the icons alone name nothing.
  await page.setViewportSize({ width: 1024, height: 768 });
  await visit(page, { saved: seen });
  await expect(page.locator('.taskbar').getByRole('button', { name: 'Search', exact: true })).toBeVisible();
  await page.getByRole('button', { name: 'Fix it yourself' }).click();
  await page.setViewportSize({ width: 860, height: 768 });
  for (const name of ['Windows tweaks', 'Changes', 'Simple', 'Full']) await expect(tunero(page).getByRole('button', { name, exact: true })).toBeVisible();
});

for (const path of ['/', '/de/']) {
  for (const width of [900, 959, 960, 1023, 1024, 1180, 1181, 1280, 1366, 1599, 1600, 1920]) {
    test(`at ${width} px the taskbar of ${path} shows the whole demo label, and the tray gives way instead`, async ({ page }) => {
      // "Nothing here touches your computer" was cut short with an ellipsis from 1024 to about 1340 px, the width of
      // most laptops, while the tray kept a slot for every icon.
      await page.setViewportSize({ width, height: 800 });
      await visit(page, { saved: seen, path });
      const box = async (selector: string) => (await page.locator(selector).boundingBox())!;
      const [watermark, start, settings, install, right] = [
        await box('.taskbar .watermark'),
        await box('.taskbar [data-anchor="start"]'),
        await box('.taskbar [data-taskbar="settings"]'),
        await box('.taskbar .install'),
        await box('.taskbar .right'),
      ];
      const cut = await page.locator('.taskbar .watermark span').evaluateAll((lines) => lines.filter((line) => line.scrollWidth > line.clientWidth + 1).length);
      expect(cut, 'lines of the demo label that are cut short').toBe(0);
      expect(watermark.x + watermark.width).toBeLessThanOrEqual(start.x);
      expect(install.x).toBeGreaterThanOrEqual(settings.x + settings.width);
      expect(right.x + right.width).toBeLessThanOrEqual(width);
      // The chevron, the network and the sound always show, whatever else the tray has room for.
      if (width < 900) return;
      const fixed = page.locator('.taskbar .tray-apps > .tray-icon:first-child, .taskbar .tray > .tray-icon');
      await expect(fixed).toHaveCount(3);
      for (const icon of await fixed.all()) {
        const at = (await icon.boundingBox())!;
        expect(at.x).toBeGreaterThanOrEqual(install.x + install.width);
        expect(at.x + at.width).toBeLessThanOrEqual(width);
        await expect(icon).toBeInViewport({ ratio: 1 });
      }
    });
  }
}

for (const width of [900, 1024, 1179, 1180, 1920]) {
  test(`at ${width} px nothing clips the focus ring of the Classic page link`, async ({ page }) => {
    await page.setViewportSize({ width, height: 800 });
    await visit(page, { saved: seen });
    const start = (await page.locator('.taskbar [data-anchor="start"]').boundingBox())!;
    const corner = page.locator('.taskbar .corner');
    const link = (await corner.boundingBox())!;
    expect(link.x + link.width).toBeLessThanOrEqual(start.x);
    // The ring is an outline 4 px outside the link; an ancestor that hides its overflow cut it to one thin line once.
    await corner.focus();
    const clipped = await corner.evaluate((link) => {
      const found: string[] = [];
      for (let el = link.parentElement; el && !el.classList.contains('taskbar'); el = el.parentElement) {
        const style = getComputedStyle(el);
        if (style.overflowX !== 'visible' || style.overflowY !== 'visible') found.push(el.className);
      }
      return found;
    });
    expect(clipped).toEqual([]);
  });
}
