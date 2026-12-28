// The language follows the browser: an English page goes to its German version for a visitor whose browser asks for
// German first. A language the visitor switched to on the site wins over that, and a German address is never sent away.
import { test, expect, visit, seen } from './demo.ts';

test.describe('a browser that asks for German', () => {
  test.use({ locale: 'de-DE' });

  for (const [from, to] of [
    ['/', '/de/'],
    ['/classic/', '/de/classic/'],
    ['/classic/?x=1#faq', '/de/classic/?x=1#faq'],
    ['/classic/#remove', '/de/classic/#entfernen'],
    ['/privacy/', '/de/datenschutz/'],
    ['/legal/', '/de/impressum/'],
  ]) {
    test(`${from} opens as ${to}`, async ({ page }) => {
      await page.goto(from);
      await expect(page).toHaveURL(new RegExp(`${to.replace(/[\\^$.*+?()[\]{}|]/g, '\\$&')}$`));
      await expect(page.locator('html')).toHaveAttribute('lang', 'de');
    });
  }

  test('a phone gets the German classic page in one step', async ({ page }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto('/');
    await expect(page).toHaveURL(/\/de\/classic\/$/);
  });

  test('English chosen in the demo\'s Settings stays English, also on the next visit', async ({ page }) => {
    await visit(page, { saved: seen });
    await expect(page).toHaveURL(/\/de\/$/);
    await page.locator('[data-taskbar="settings"]').click();
    const settings = page.locator('[data-window="settings"]');
    await settings.getByRole('button', { name: 'Zeit und Sprache' }).click();
    await settings.getByRole('link', { name: 'English' }).click();
    await expect(page.locator('html')).toHaveAttribute('lang', 'en');
    await expect(page).toHaveURL(/localhost:\d+\/$/);
    await page.goto('/classic/');
    await expect(page.locator('html')).toHaveAttribute('lang', 'en');
  });

  test('the address of a page that does not exist is not sent anywhere', async ({ page }) => {
    const response = await page.goto('/no-such-page/');
    expect(response?.status()).toBe(404);
    await expect(page).toHaveURL(/\/no-such-page\/$/);
  });
});

test.describe('a browser that asks for French, then German, then English', () => {
  test.use({ locale: 'fr-FR' });

  test('gets German: it comes before English', async ({ page }) => {
    await page.addInitScript(() => Object.defineProperty(navigator, 'languages', { get: () => ['fr-FR', 'fr', 'de', 'en'] }));
    await page.goto('/classic/');
    await expect(page).toHaveURL(/\/de\/classic\/$/);
  });

  test('gets English when it names neither', async ({ page }) => {
    await page.goto('/classic/');
    await expect(page).toHaveURL(/localhost:\d+\/classic\/$/);
  });
});

test('a browser that asks for English keeps a German address, and German chosen on the classic page is kept', async ({ page }) => {
  // The default browser of these tests asks for English, as a search engine does.
  await page.goto('/de/classic/');
  await expect(page.locator('html')).toHaveAttribute('lang', 'de');
  await page.goto('/classic/');
  await expect(page.locator('html')).toHaveAttribute('lang', 'en');
  await page.getByRole('link', { name: 'Deutsch' }).click();
  await expect(page).toHaveURL(/\/de\/classic\/$/);
  await page.goto('/privacy/');
  await expect(page).toHaveURL(/\/de\/datenschutz\/$/);
});

test('the link to the binding German legal notice is not a choice of language', async ({ page }) => {
  await page.goto('/legal/');
  await page.getByRole('link', { name: 'German version' }).click();
  await expect(page).toHaveURL(/\/de\/impressum\/$/);
  await page.goto('/classic/');
  await expect(page.locator('html')).toHaveAttribute('lang', 'en');
});
