// The window that asks before every change, as the app has one for all of them: nothing changes before a yes, a tick
// taken away leaves its change out, the result takes back single changes, and the keyboard stays in it.
import { test, expect, visit, saved, seen, appString, confirm, improve, nav, plain, scan, sheet, symptom, tunero, widget } from './demo.ts';

const applied = async (page: Parameters<typeof saved>[0]) => ((await saved(page))?.applied ?? []).map((c) => c.id);

test('nothing changes before the window has a yes, and Cancel gives the focus back', async ({ page }) => {
  await visit(page, { saved: seen });
  await scan(page);
  const button = tunero(page).getByRole('button', { name: /^Improve \d settings$/ });
  await button.click();
  await expect(sheet(page)).toHaveAttribute('data-sheet', 'ask');
  await expect(widget(page)).toContainText('60 Hz');
  await sheet(page).getByRole('button', { name: 'Cancel' }).click();
  await expect(sheet(page)).toHaveCount(0);
  await expect(button).toBeFocused();
  expect(await applied(page)).toEqual([]);
});

test('Esc closes the question, not Tunero, and Tab stays in it', async ({ page }) => {
  await visit(page, { saved: seen });
  await scan(page);
  await tunero(page).locator('[data-auto="improve"]').click();
  await expect(sheet(page).locator('[data-auto="sheet:go"]')).toBeFocused();
  for (let i = 0; i < 10; i++) {
    await page.keyboard.press('Tab');
    expect(await page.evaluate(() => document.activeElement?.closest('[data-sheet]') !== null), `after ${i + 1} tabs`).toBe(true);
  }
  await page.keyboard.press('Escape');
  await expect(sheet(page)).toHaveCount(0);
  await expect(tunero(page)).toBeVisible();
});

test('a change without its tick is left out, and the result takes back a single one', async ({ page }) => {
  await visit(page, { saved: seen });
  await scan(page);
  await tunero(page).locator('[data-auto="improve"]').click();
  await sheet(page).getByRole('checkbox', { name: plain('input.mouseAccelOff') }).uncheck();
  await sheet(page).locator('[data-auto="sheet:go"]').click();
  await expect(sheet(page).getByRole('heading', { name: '3 settings are improved' })).toBeVisible();
  expect(await applied(page)).not.toContain('input.mouseAccelOff');
  await expect(widget(page)).toContainText('144 Hz');
  await sheet(page).getByRole('button', { name: appString('Changes_UndoName', 'en').replace('{0}', plain('fix.refreshRate')) }).click();
  await expect(widget(page)).toContainText('60 Hz');
  await expect(sheet(page).getByRole('button', { name: 'Done' })).toBeFocused();
});

test('a set applies what it lists, shows the registry values, and Changes undoes a single one', async ({ page }) => {
  await visit(page, { saved: { ...seen, scanned: true, window: 'tunero' } });
  await nav(page, 'tweaks').click();
  await tunero(page).locator('[data-auto="set:ads"]').click();
  await tunero(page).getByRole('button', { name: 'Apply all (6)' }).click();
  await sheet(page).getByRole('button', { name: 'Show exact values' }).click();
  await expect(sheet(page)).toContainText('HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager\\SubscribedContent-338389Enabled');
  await confirm(page);
  expect(await applied(page)).toHaveLength(6);
  await expect(tunero(page).getByRole('switch', { name: plain('privacy.suggestionsOff') })).toBeChecked();
  await nav(page, 'changes').click();
  await tunero(page).getByRole('button', { name: appString('Changes_UndoName', 'en').replace('{0}', plain('privacy.suggestionsOff')) }).click();
  await confirm(page);
  expect(await applied(page)).not.toContain('privacy.suggestionsOff');
});

test('the exact name and the values of each change are in the full view', async ({ page }) => {
  await visit(page, { saved: { ...seen, scanned: true, window: 'tunero' } });
  await improve(page);
  await nav(page, 'changes').click();
  await expect(tunero(page).getByText(plain('power.turboRestore'), { exact: true })).toBeVisible();
  await tunero(page).getByRole('button', { name: 'Full', exact: true }).click();
  await expect(tunero(page).getByText('Restore processor turbo', { exact: true })).toBeVisible();
  await tunero(page).getByText('3 values').click();
  await expect(tunero(page)).toContainText('HKCU\\Control Panel\\Mouse\\MouseSpeed');
  await expect(tunero(page).getByRole('link', { name: 'Explanation and sources' }).first()).toHaveAttribute('href', '/tweaks/input.mouseAccelOff/');
});

test('removing an app asks first; it is gone from Start and can only be installed again', async ({ page }) => {
  await visit(page, { saved: { ...seen, scanned: true, window: 'tunero' } });
  await nav(page, 'apps').click();
  await tunero(page).getByRole('button', { name: /Clipchamp/ }).click();
  await expect(sheet(page)).toContainText('Removing an app cannot be undone here.');
  await sheet(page).locator('[data-auto="sheet:go"]').click();
  await expect(sheet(page)).toHaveCount(0);
  expect(await saved(page)).toMatchObject({ applied: [{ kind: 'app' }] });
  await page.locator('[data-anchor="start"]').click();
  await expect(page.getByRole('dialog', { name: 'Start' })).not.toContainText('Clipchamp');
});

test('each problem names what the scan found for it and the pages of its checks', async ({ page }) => {
  await visit(page, { saved: { ...seen, scanned: true, window: 'tunero' } });
  await tunero(page).getByRole('button', { name: appString('SymptomTile_slowStart', 'en') }).click();
  await expect(nav(page, 'fix')).toHaveAttribute('aria-current', 'page');
  await expect(tunero(page).getByRole('heading', { name: symptom('slowStart', 'en').title })).toBeVisible();
  await expect(tunero(page).locator('.content li a').first()).toHaveAttribute('href', /^\/(?:checks|tweaks)\//);
  await tunero(page).getByRole('button', { name: /^Open/ }).click();
  await expect(nav(page, 'startup')).toHaveAttribute('aria-current', 'page');
});
