// The explanation pages (/tweaks/, /checks/, /left-out/) and the undo test: they read without a script, their links lead
// somewhere, and the search finds a page by what people type.
import { readFileSync, existsSync } from 'node:fs';
import { test, expect } from './demo.ts';

test('every address of the sitemap exists, and every link inside the site leads to a page', () => {
  const paths = [...readFileSync('dist/sitemap.xml', 'utf8').matchAll(/<loc>https:\/\/tunero\.dev([^<]+)<\/loc>/g)].map((m) => m[1]);
  // 344 explanation pages and 36 left-out tweaks or more, in two languages, with the lists and the pages around them.
  expect(paths.length).toBeGreaterThan(760);
  expect(new Set(paths).size).toBe(paths.length);
  const missing = new Set<string>();
  for (const path of paths) {
    const file = `dist${path}index.html`;
    if (!existsSync(file)) {
      missing.add(path);
      continue;
    }
    const html = readFileSync(file, 'utf8');
    for (const [, href] of html.matchAll(/<a [^>]*href="([^"]+)"/g)) {
      const [to, hash] = href.split('#');
      if (/^https?:|^mailto:/.test(to)) continue;
      const target = to === '' ? file : `dist${to}${to.endsWith('/') ? 'index.html' : ''}`;
      if (!existsSync(target)) missing.add(`${path} -> ${href}`);
      // The classic page's anchors have tests of their own (visitors.spec.ts).
      else if (hash && target.endsWith('.html') && !readFileSync(target, 'utf8').includes(`id="${hash}"`)) missing.add(`${path} -> ${href}`);
    }
  }
  expect([...missing]).toEqual([]);
});

test('no explanation page skips a level of headings, and each result of a check is a heading', () => {
  const paths = [...readFileSync('dist/sitemap.xml', 'utf8').matchAll(/<loc>https:\/\/tunero\.dev([^<]+)<\/loc>/g)].map((m) => m[1]).filter((path) => /\/(tweaks|checks|left-out)\//.test(path));
  const skipped: string[] = [];
  for (const path of paths) {
    const levels = [...readFileSync(`dist${path}index.html`, 'utf8').matchAll(/<h([1-6])[ >]/g)].map((m) => Number(m[1]));
    const at = levels.findIndex((level, i) => level > (levels[i - 1] ?? 0) + 1);
    if (at >= 0) skipped.push(`${path}: h${levels[at - 1]} to h${levels[at]}`);
  }
  expect(skipped).toEqual([]);
  expect(readFileSync('dist/checks/A.xmp/index.html', 'utf8')).toMatch(/<h3 class="status"[^>]*>OK<\/h3>/);
});

test('every check page says that its first sentence is what the scan reports', () => {
  for (const [prefix, label] of [['', 'What the scan says when it finds this'], ['/de', 'Das meldet der Scan, wenn er so etwas findet']] as const) {
    const paths = [...readFileSync('dist/sitemap.xml', 'utf8').matchAll(/<loc>https:\/\/tunero\.dev([^<]+)<\/loc>/g)].map((m) => m[1]).filter((path) => path.startsWith(`${prefix}/checks/`) && path !== `${prefix}/checks/`);
    expect(paths.length).toBeGreaterThan(60);
    expect(paths.filter((path) => !readFileSync(`dist${path}index.html`, 'utf8').includes(label))).toEqual([]);
  }
});

test.describe('without JavaScript', () => {
  test.use({ javaScriptEnabled: false });

  test('a tweak page says what changes, how to undo it and where that comes from', async ({ page }) => {
    await page.goto('/tweaks/gpu.hags/');
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Hardware-accelerated GPU scheduling (HAGS)');
    await expect(page.locator('#changes')).toContainText('HwSchMode');
    await expect(page.locator('#undo')).toContainText('Restores the values from before the first change');
    await expect(page.locator('#sources li').first().getByRole('link')).toHaveAttribute('href', /^https:/);
    await page.locator('a.cite').first().click();
    await expect(page).toHaveURL(/#source-\d+$/);
  });

  test('the lists show every page, and no search that would do nothing', async ({ page }) => {
    await page.goto('/checks/');
    expect(await page.locator('.entries > li:visible').count()).toBeGreaterThanOrEqual(60);
    await expect(page.getByRole('searchbox')).toHaveCount(0);
  });
});

test('the search finds a tweak, a check and a left-out tweak, also from an address', async ({ page }) => {
  await page.goto('/tweaks/');
  const box = page.getByRole('searchbox', { name: 'Search all explanations' });
  const results = page.locator('.results > li');
  await box.fill('HwSchMode');
  await expect(results.first().getByRole('link')).toHaveAttribute('href', '/tweaks/gpu.hags/');
  await expect(page.getByRole('status')).toHaveText('1 result');
  await box.fill('nagle');
  await expect(results.first()).toContainText('Left out');
  await box.fill('zzzz');
  await expect(page.getByRole('status')).toContainText('Nothing found');
  await expect(results).toHaveCount(0);
  await box.fill('');
  await expect(page.getByRole('status')).toHaveText('');

  await page.goto('/de/checks/?q=xmp');
  await expect(page.locator('.results > li').first().getByRole('link')).toHaveAttribute('href', '/de/checks/A.xmp/');
});

test('when the list does not load, the search says so', async ({ page }) => {
  await page.route('**/explanations.json', (route) => route.abort());
  await page.goto('/tweaks/');
  await page.getByRole('searchbox').fill('dns');
  await expect(page.getByRole('status')).toContainText('could not load');
});

for (const [path, name] of [
  ['/tweaks/gpu.hags/', 'Details and questions'],
  ['/de/left-out/tcpNoDelay/', 'Details und Fragen'],
] as const) {
  test(`"${name}" leads to the page that has them`, async ({ page }) => {
    await page.goto(path);
    await page.getByRole('link', { name }).click();
    await expect(page.locator('#faq')).toHaveCount(1);
    await expect(page).toHaveURL(/\/classic\/$/);
  });
}

test('the language switch stays on the page', async ({ page }) => {
  await page.goto('/left-out/coreParkingOff/');
  await page.getByRole('link', { name: 'Deutsch' }).click();
  await expect(page).toHaveURL(/\/de\/left-out\/coreParkingOff\/$/);
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Core Parking aus');
});

test.describe('on a phone', () => {
  test.use({ viewport: { width: 360, height: 740 } });

  for (const path of ['/tweaks/', '/de/checks/A.xmp/', '/tweaks/explorer.classicContextMenu/', '/de/left-out/mediaDeviceEncryptionOff/', '/undo-test/']) {
    test(`${path} fits the width`, async ({ page }) => {
      await page.goto(path);
      expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(360);
    });
  }
});
