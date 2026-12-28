// What different visitors need and once did not get: a laptop with a short browser window (the headline ran under the
// taskbar, notifications covered the "This PC" widget, Start lost its foot), someone who searches Start for winget or
// "uninstall", someone on a Mac or a phone who cannot run the exe, someone who wants a tweak's sources, and a phone
// visitor on the long classic page.
import { existsSync } from 'node:fs';
import type { Page } from '@playwright/test';
import { test, expect, visit, seen, tunero, nav, scan } from './demo.ts';

type Box = { x: number; y: number; width: number; height: number };
const overlap = (a: Box, b: Box) => a.x < b.x + b.width && b.x < a.x + a.width && a.y < b.y + b.height && b.y < a.y + a.height;

/** The headline's visible parts as one box (the section itself spans the band they are centred in). */
async function heroBox(page: Page): Promise<Box> {
  return page.evaluate(() => {
    const parts = [...document.querySelectorAll<HTMLElement>('.hero > *')].filter((part) => part.checkVisibility({ visibilityProperty: true }));
    const boxes = parts.map((part) => part.getBoundingClientRect()).filter((box) => box.width > 0 && box.height > 0);
    if (boxes.length === 0) throw new Error('no headline');
    const x = Math.min(...boxes.map((b) => b.left));
    const y = Math.min(...boxes.map((b) => b.top));
    return { x, y, width: Math.max(...boxes.map((b) => b.right)) - x, height: Math.max(...boxes.map((b) => b.bottom)) - y };
  });
}

// The headline alone at every small size, with the letters of this PC and with wide ones, as a PC without Segoe UI has them.
// A test for every two widths: a build server takes long to lay the page out anew for each size.
for (const path of ['/', '/de/'])
  for (const font of ['', 'Verdana, "DejaVu Sans"'])
    for (const widths of [[900, 940], [1000, 1060], [1061, 1100], [1150, 1199], [1200, 1280], [1366]])
      test(`the headline on ${path} ends above the taskbar at ${widths.join(' and ')} px${font && ' with wide letters'}`, async ({ page }) => {
        await visit(page, { saved: seen, path });
        if (font) await page.addStyleTag({ content: `:root { --font: ${font} !important; --font-display: ${font} !important; } .hero * { letter-spacing: 0.02em !important; }` });
        await expect(page.locator('.hero .cta')).toBeVisible();
        const under: string[] = [];
        for (const width of widths)
          for (const height of [380, 419, 420, 460, 461, 500, 519, 520, 540, 541, 580, 640, 641, 660, 661, 700, 701, 760, 761, 800, 801]) {
            await page.setViewportSize({ width, height });
            const hero = await heroBox(page);
            const taskbar = await page.evaluate(() => document.querySelector('.taskbar')!.getBoundingClientRect().top);
            if (hero.y < 0 || hero.y + hero.height > taskbar) under.push(`${width} x ${height}: ${hero.y} to ${hero.y + hero.height}, taskbar ${taskbar}`);
          }
        expect(under).toEqual([]);
      });

// Inner sizes of browser windows on laptop screens, and a zoomed or docked one: far less tall than the screen.
for (const [width, height, path] of [
  [1366, 650, '/'],
  [1280, 600, '/de/'],
  [1093, 500, '/de/'],
  [960, 540, '/'],
  [911, 420, '/de/'],
] as const) {
  test(`at ${width} x ${height} on ${path} nothing on the arriving desktop covers anything else`, async ({ page }) => {
    await page.setViewportSize({ width, height });
    await visit(page, { saved: seen, path });
    // The arrival's pile has had its time. On the smallest sizes a font that runs to more lines (Linux has no Segoe UI)
    // leaves no room for even one notification, so none is a valid outcome here.
    await page.locator('.desktop.ready').waitFor({ state: 'attached' });
    await page.waitForTimeout(3500);
    const taskbar = (await page.locator('.taskbar').boundingBox())!;
    const hero = await heroBox(page);
    expect(hero.y, 'headline top').toBeGreaterThanOrEqual(0);
    expect(hero.y + hero.height, 'headline above the taskbar').toBeLessThanOrEqual(taskbar.y);
    for (const selector of ['.tip', 'nav.site', '.icons', '.widget']) {
      const other = await page.locator(selector).boundingBox();
      if (other) expect(overlap(hero, other), `headline over ${selector}`).toBe(false);
    }
    const icons = (await page.locator('.icons').boundingBox())!;
    expect(icons.y + icons.height, 'last icon above the taskbar').toBeLessThanOrEqual(taskbar.y);
    const widget = (await page.locator('.widget').boundingBox())!;
    for (const toast of await page.locator('.toasts .toast').all()) expect(overlap((await toast.boundingBox())!, widget), 'notification over the widget').toBe(false);

    // Start keeps its foot (the account and the power button) in view when it has to scroll.
    await page.locator('[data-anchor="start"]').click();
    const start = (await page.getByRole('dialog', { name: /^Start$/ }).boundingBox())!;
    const foot = (await page.locator('.start footer').boundingBox())!;
    expect(foot.y + foot.height).toBeLessThanOrEqual(start.y + start.height + 1);
    expect(start.y).toBeGreaterThanOrEqual(0);
    await page.keyboard.press('Escape');

    // The end card fits between the top and the taskbar.
    await page.locator('.hero .cta').click();
    const end = page.locator('.end');
    await expect(end).toBeVisible();
    const card = (await end.boundingBox())!;
    expect(card.y).toBeGreaterThanOrEqual(0);
    expect(card.y + card.height).toBeLessThanOrEqual(taskbar.y);
    await expect(end.getByRole('link', { name: /Install|installieren/ })).toBeInViewport();
  });
}

test('a window opened right at the arrival is not covered by the pile of notifications', async ({ page }) => {
  await page.setViewportSize({ width: 1536, height: 740 });
  await visit(page, { saved: { ...seen, window: 'tunero' } });
  await page.waitForTimeout(2500);
  await expect(page.locator('.toasts .toast')).toHaveCount(1);
});

test('where not even one notification fits below the widget, none shows', async ({ page }) => {
  // A notification far taller than any font draws it: it can never fit between the widget and the taskbar here.
  await page.addInitScript(() =>
    document.addEventListener('DOMContentLoaded', () => {
      const style = document.createElement('style');
      style.textContent = '.toasts .toast p { min-height: 200px }';
      document.head.append(style);
    }),
  );
  await page.setViewportSize({ width: 911, height: 420 });
  await visit(page, { saved: seen, path: '/de/' });
  await page.waitForTimeout(3500);
  await expect(page.locator('.toasts .toast')).toHaveCount(0);
  // And it stays that way: the next ones do not come and go.
  await page.waitForTimeout(5000);
  await expect(page.locator('.toasts .toast')).toHaveCount(0);
});

test.describe('Start search finds what visitors type', () => {
  for (const [path, query, result] of [
    ['/', 'winget', 'Install with winget, Chocolatey or Scoop'],
    ['/', 'choco', 'Install with winget, Chocolatey or Scoop'],
    ['/', 'uninstall', 'Remove Tunero completely'],
    ['/', 'windows 10', 'Which Windows versions it runs on'],
    ['/', 'bug', 'Report a problem'],
    ['/', 'donate', 'Support the project'],
    ['/', 'virus', 'Why trust it'],
    ['/', 'update', 'Changelog'],
    ['/', 'fps', 'Ratings of every check and tweak'],
    ['/', 'scan', 'Tunero'],
    ['/de/', 'deinstallieren', 'Tunero vollständig entfernen'],
    ['/de/', 'spenden', 'Das Projekt unterstützen'],
    ['/de/', 'fehler', 'Fehler melden'],
    ['/de/', 'win 10', 'Unter welchen Windows-Versionen es läuft'],
  ] as const) {
    test(`${path}: "${query}" finds ${result}`, async ({ page }) => {
      await visit(page, { saved: seen, path });
      await page.locator('[data-anchor="start"]').click();
      await page.getByRole('searchbox').fill(query);
      await expect(page.locator('.results .result').filter({ has: page.locator('strong', { hasText: new RegExp(`^${result}$`) }) })).toHaveCount(1);
    });
  }

  test('a search without results points to the details page', async ({ page }) => {
    await visit(page, { saved: seen });
    await page.locator('[data-anchor="start"]').click();
    await page.getByRole('searchbox').fill('qwertz');
    await expect(page.locator('.results').getByRole('link', { name: 'Details and FAQ' })).toHaveAttribute('href', '/classic/');
  });

  test('the questions it links to exist on the details page', async ({ page }) => {
    await visit(page, { saved: seen });
    await page.locator('[data-anchor="start"]').click();
    for (const query of ['uninstall', 'windows 10', 'winget', 'fps']) {
      await page.getByRole('searchbox').fill(query);
      const href = (await page.locator('.results a.result').first().getAttribute('href'))!;
      const [, hash] = href.split('#');
      const response = await page.request.get(href.split('#')[0]);
      expect(await response.text(), href).toContain(`id="${hash}"`);
    }
  });
});

test('a tweak and a finding show their sources and their explanation page', async ({ page }) => {
  await visit(page, { saved: seen });
  await scan(page);
  await tunero(page).getByRole('button', { name: /^What can I do/ }).click();
  await expect(tunero(page).locator('.own').getByRole('link', { name: 'The whole explanation' })).toHaveAttribute('href', '/checks/A.xmp/');
  // In the simple view the details unfold under the row; in the full one they stand beside the table.
  for (const [view, set, id] of [['Simple', '[data-auto="set:ads"]', 'privacy.suggestionsOff'], ['Full', '', 'power.turboRestore']]) {
    await tunero(page).getByRole('button', { name: view, exact: true }).click();
    await nav(page, 'tweaks').click();
    if (set) await tunero(page).locator(set).click();
    await tunero(page).locator('.tweak .pick').first().click();
    const details = tunero(page).locator('.pane, .inline').filter({ visible: true });
    await expect(details.getByRole('heading', { name: 'Sources' })).toBeVisible();
    await expect(details.locator('.sources a').first()).toHaveAttribute('href', /^https:\/\/learn\.microsoft\.com\//);
    await expect(details.getByRole('link', { name: 'The whole explanation' })).toHaveAttribute('href', `/tweaks/${id}/`);
  }
});

test.describe('not on a Windows PC', () => {
  test.use({ userAgent: 'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0.0.0 Safari/537.36' });

  test('Install says the exe needs a Windows PC and offers the link to copy', async ({ page }) => {
    await visit(page, { saved: seen });
    await page.evaluate(() => document.addEventListener('click', (event) => event.preventDefault(), true));
    await page.locator('.taskbar .install').click();
    const note = page.getByRole('status').filter({ hasText: 'Tunero is for Windows 11 PCs' });
    await expect(note).toBeVisible();
    await expect(note).not.toContainText('SmartScreen');
    await expect(note.getByRole('button', { name: 'Copy link' })).toBeVisible();
  });

  test('on a phone the details page offers to send the link to the PC', async ({ page }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto('/classic/');
    await expect(page.getByRole('button', { name: 'Send the link to your PC' })).toBeVisible();
    await expect(page.getByText('Tunero runs on Windows 11 PCs only')).toBeVisible();
  });
});

test('on a Windows PC the details page does not offer to send the link elsewhere', async ({ page }) => {
  await page.goto('/classic/');
  await expect(page.getByRole('button', { name: 'Send the link to your PC' })).toBeHidden();
});

test.describe('the long details page on a phone', () => {
  test.use({ viewport: { width: 390, height: 844 } });

  for (const [path, full] of [['/classic/', 'Open it full size'], ['/de/classic/', 'In voller Größe öffnen']] as const) {
    test(`${path} shows the real app, in its language, and opens it full size`, async ({ page, request }) => {
      await page.goto(path);
      const picture = page.locator('.shot img');
      await expect(picture).toBeVisible();
      expect(await picture.evaluate((img: HTMLImageElement) => img.decode().then(() => img.naturalWidth))).toBeGreaterThan(0);
      expect(await picture.getAttribute('alt')).toMatch(path.startsWith('/de/') ? /Übersicht/ : /Overview/);
      const href = (await page.getByRole('link', { name: full }).getAttribute('href'))!;
      expect(href).toContain(path.startsWith('/de/') ? 'overview-de-dark' : 'overview-en-dark');
      expect((await request.get(href)).ok()).toBe(true);
    });
  }

  test('jump links lead to each part, and the header stays in reach', async ({ page }) => {
    await page.goto('/classic/');
    const sections = page.getByRole('navigation', { name: 'On this page' });
    for (const [name, id] of [['Download', 'download'], ['Why trust it', 'trust'], ['Ratings', 'ratings'], ['Questions', 'faq']]) {
      await sections.getByRole('link', { name, exact: true }).click();
      await expect(page).toHaveURL(new RegExp(`#${id}$`));
      const heading = page.locator(`#${id} h2`).first();
      const masthead = (await page.locator('.masthead').boundingBox())!;
      expect((await heading.boundingBox())!.y, `${id} heading below the header`).toBeGreaterThanOrEqual(masthead.y + masthead.height - 1);
      await expect(page.locator('.masthead')).toBeInViewport();
      await page.evaluate(() => scrollTo(0, 0));
    }
  });

  test('the questions answer which Windows it needs and where to report a problem', async ({ page }) => {
    await page.goto('/classic/');
    await expect(page.locator('#windows h3')).toHaveText('Which Windows versions does it run on?');
    await expect(page.locator('#help').getByRole('link')).toHaveAttribute('href', 'https://github.com/jozuern/Tunero/issues/new/choose');
  });

  test('the language switch keeps the question the visitor is reading', async ({ page }) => {
    await page.goto('/classic/#remove');
    await page.getByRole('link', { name: 'Deutsch' }).click();
    await expect(page).toHaveURL(/\/de\/classic\/#entfernen$/);
    await page.getByRole('link', { name: 'English' }).click();
    await expect(page).toHaveURL(/\/classic\/#remove$/);
  });
});

test('the start page offers the download with its facts, and pictures of the real app', async ({ page }) => {
  await visit(page, { saved: seen });
  const hero = page.locator('.hero');
  await expect(hero.getByRole('link', { name: 'Download Tunero.exe' })).toHaveAttribute('href', /releases\/latest\/download\/Tunero\.exe$/);
  await expect(hero).toContainText('Free, signed, for Windows 11 25H2 or newer.');
  await expect(hero.locator('code')).toHaveText('winget install jozuern.Tunero');
  await hero.getByRole('button', { name: 'Screenshots of the real app' }).click();
  const photos = page.getByRole('dialog', { name: 'Screenshots' });
  for (const name of ['Overview', 'Windows tweaks', 'Search', 'This PC']) {
    await photos.getByRole('button', { name, exact: true }).click();
    const picture = photos.getByRole('img', { name: `Screenshot of Tunero: ${name}` });
    await expect(picture).toBeVisible();
    expect(await picture.evaluate((img: HTMLImageElement) => img.decode().then(() => img.naturalWidth))).toBeGreaterThan(0);
  }
  await expect(page.locator('[data-taskbar="screens"]')).toBeVisible();
  await photos.getByRole('button', { name: 'Close', exact: true }).click();
  await expect(page.locator('[data-taskbar="screens"]')).toHaveCount(0);
});

test('every name on the rating board opens its explanation page', async ({ page }) => {
  await page.goto('/classic/');
  const names = page.locator('#ratings a.name');
  expect(await names.count()).toBeGreaterThan(250);
  // A name without a link is a claim without its sources.
  expect(await page.locator('#ratings .name').count()).toBe(await names.count());
  for (const href of await names.evaluateAll((links) => links.map((link) => link.getAttribute('href')!))) {
    expect(href).toMatch(/^\/(?:tweaks|checks)\/[^/]+\/$/);
    expect(existsSync(`dist${href}index.html`), href).toBe(true);
  }
});

test.describe('without JavaScript', () => {
  test.use({ javaScriptEnabled: false });

  test('the details page shows the install commands but no Copy buttons, which would do nothing', async ({ page }) => {
    await page.goto('/classic/');
    await expect(page.locator('.managers code').first()).toBeVisible();
    for (const button of await page.locator('.managers button').all()) await expect(button).toBeHidden();
  });
});
