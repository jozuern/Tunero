// The ways out of the demo desktop: the repository, the legal notice and the privacy policy, which the start page had
// no visible link to (only the classic page's footer had them), and what Install says and does.
import { test, expect, visit, seen } from './demo.ts';

const repo = 'https://github.com/jozuern/Tunero';

for (const [path, legal, privacy] of [
  ['/', '/legal/', '/privacy/'],
  ['/de/', '/de/impressum/', '/de/datenschutz/'],
] as const) {
  test(`the desktop of ${path} links to the repository, the legal notice and the privacy policy`, async ({ page }) => {
    await visit(page, { saved: seen, path });
    const shortcut = page.locator('.icons').getByRole('link', { name: /^GitHub/ });
    await expect(shortcut).toBeVisible();
    await expect(shortcut).toHaveAttribute('href', repo);
    await expect(shortcut).toHaveAttribute('target', '_blank');
    await expect(page.locator('.hero').getByRole('link', { name: /GitHub/ })).toHaveAttribute('href', repo);
    const site = page.locator('.site');
    await expect(site.getByRole('link')).toHaveCount(2);
    await expect(site.getByRole('link').nth(0)).toHaveAttribute('href', legal);
    await expect(site.getByRole('link').nth(1)).toHaveAttribute('href', privacy);
    for (const link of await site.getByRole('link').all()) await expect(link).toBeInViewport({ ratio: 1 });
  });
}

for (const [width, height] of [
  [1280, 585],
  [1280, 540],
  [1366, 633],
  [1920, 945],
]) {
  test(`at ${width} x ${height} the legal links stay clear of the icons and the taskbar`, async ({ page }) => {
    // The inner size of a browser window on common laptop screens: far less tall than the screen itself.
    await page.setViewportSize({ width, height });
    await visit(page, { saved: seen });
    const icons = (await page.locator('.icons').boundingBox())!;
    const site = (await page.locator('.site').boundingBox())!;
    const taskbar = (await page.locator('.taskbar').boundingBox())!;
    expect(site.y).toBeGreaterThanOrEqual(icons.y + icons.height);
    expect(site.y + site.height).toBeLessThanOrEqual(taskbar.y);
  });
}

test('Start finds the source code and the legal notice', async ({ page }) => {
  await visit(page, { saved: seen });
  await page.locator('[data-anchor="start"]').click();
  const start = page.getByRole('dialog', { name: 'Start' });
  await expect(start.getByRole('link', { name: /^GitHub/ })).toHaveAttribute('href', repo);
  for (const query of ['git', 'github', 'source', 'repo']) {
    await start.getByRole('searchbox').fill(query);
    await expect(start.locator('.results').getByRole('link', { name: /Source code/ }), query).toHaveAttribute('href', repo);
  }
  await start.getByRole('searchbox').fill('legal');
  await expect(start.locator('.results').getByRole('link', { name: /Legal notice/ })).toHaveAttribute('href', '/legal/');
});

test('after a click on Install a note says the download runs and where to read about the SmartScreen warning', async ({ page }) => {
  await visit(page, { saved: seen });
  // The click counts, the download itself does not start in the test.
  await page.evaluate(() => document.addEventListener('click', (event) => event.preventDefault(), true));
  const note = page.getByRole('status').filter({ hasText: 'The download has started' });
  await expect(note).toHaveCount(0);
  await page.locator('.taskbar .install').click();
  await expect(note).toBeVisible();
  await expect(note.getByRole('link')).toHaveAttribute('href', '/classic/#smartscreen');
  await note.getByRole('button', { name: 'Dismiss' }).click();
  await expect(note).toHaveCount(0);
});

test('in the compact layout Install still downloads on a Windows PC, and says so', async ({ page }) => {
  // The compact layout is what a desktop browser gets when its window is made narrow after the start: it offered a
  // link to copy "for your PC" there, to someone who is on that PC.
  await page.setViewportSize({ width: 1024, height: 768 });
  await visit(page, { saved: seen });
  await page.setViewportSize({ width: 860, height: 768 });
  const install = page.locator('.taskbar .install');
  await expect(install).toHaveAttribute('href', /\/releases\/latest\/download\/Tunero\.exe$/);
  await page.evaluate(() => document.addEventListener('click', (event) => event.preventDefault(), true));
  await install.click();
  await expect(page.getByRole('status').filter({ hasText: 'The download has started' })).toBeInViewport({ ratio: 1 });
});

test.describe('not on a Windows PC', () => {
  test.use({ userAgent: 'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0.0.0 Safari/537.36' });

  test('in the compact layout Install copies the link to open on a PC', async ({ page }) => {
    await page.setViewportSize({ width: 1024, height: 768 });
    await visit(page, { saved: seen });
    await page.setViewportSize({ width: 860, height: 768 });
    await expect(page.locator('.taskbar').getByRole('button', { name: 'Link for your PC' })).toBeVisible();
  });
});
