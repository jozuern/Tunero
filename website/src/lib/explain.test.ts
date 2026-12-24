import { test } from 'node:test';
import assert from 'node:assert/strict';
import { changes, undoTexts } from './changes.ts';
import { checkIds, checkTheme, explainPage, pageIds, sourceLines, themes, tweakIds } from './explain.ts';
import { allTweaks, counts } from './repo.ts';

for (const lang of ['en', 'de'] as const) {
  test(`every explanation page builds in ${lang}, complete`, () => {
    assert.equal(checkIds.length, counts.checks);
    assert.ok(tweakIds.length > 250);
    for (const id of pageIds) {
      const page = explainPage(lang, id);
      assert.ok(page.title && page.summary.length > 0 && page.sections.length > 0, id);
      assert.ok(page.description.length > 20 && !/\{\{|:::|\*\*|\[\d\]/.test(page.description), `${id}: ${page.description}`);
      assert.ok(page.sources.length > 0 || id === 'retired', `${id} has no source`);
      assert.ok(page.related.length >= 1, `${id} has ${page.related.length} related pages`);
      assert.ok(!page.related.some((link) => link.title === page.title), id);
      const html = JSON.stringify(page);
      // Marks of the Markdown, of the blocks and of the placeholders never reach the reader.
      assert.ok(!/:::|\{\{|\*\*|\\u0001|undefined|NaN/.test(html), `${id}: ${html.match(/.{40}(?::::|\{\{|\*\*|\\u0001|undefined|NaN).{40}/)?.[0]}`);
      for (const [, at] of html.matchAll(/#source-(\d+)/g)) assert.ok(Number(at) <= page.sources.length, `${id}: [${at}]`);
    }
  });
}

test('both languages have the same sections, results and related pages', () => {
  for (const id of pageIds) {
    const [en, de] = [explainPage('en', id), explainPage('de', id)];
    assert.deepEqual(de.sections.map((x) => x.id), en.sections.map((x) => x.id), id);
    assert.equal(de.outcomes.length, en.outcomes.length, id);
    assert.deepEqual(de.related.map((x) => x.href), en.related.map((x) => `/de${x.href}`), id);
  }
});

test('every check has a theme, and every page stands in its list once', () => {
  assert.deepEqual(checkIds.filter((id) => checkTheme(id) === 'other'), [], 'add them to checkThemes in src/lib/explain.ts');
  for (const [kind, ids] of [['check', checkIds], ['tweak', tweakIds]] as const) {
    const listed = themes('en', kind).flatMap((theme) => theme.pages.map((page) => page.id));
    assert.deepEqual([...listed].sort(), [...ids].sort());
  }
});

test('what changes is what the catalog writes, for every tweak', () => {
  for (const tweak of allTweaks) assert.ok(changes(tweak, 'en').length > 0, tweak.id);
  const page = explainPage('en', 'gpu.hags');
  assert.deepEqual(page.changes![0].items[0], { where: 'HKLM\\SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers', name: 'HwSchMode', to: '2', kind: 'DWORD', usual: undefined, code: true });
  assert.equal(explainPage('en', 'network.dnsServers').changes!.length, 5);
  // The app builds these on the PC: the page says so instead of showing nothing.
  assert.equal(explainPage('en', 'startup.runkey').changes, undefined);
  assert.deepEqual(explainPage('en', 'F1.refresh').changes, []);
});

test('a tweak that touches the start of Windows says how to get back', () => {
  const boot = allTweaks.find((tweak) => tweak.actions.some((action) => action.type === 'bcd'));
  assert.ok(boot && undoTexts(boot, 'en').some((text) => text.includes('recovery environment')));
});

test('a rating of 0 is said in words, never as a number', () => {
  for (const id of pageIds) {
    const page = explainPage('en', id);
    assert.ok(!page.facts.some((fact) => /\b0 of 5/.test(`${fact.value} ${fact.note}`)), id);
    assert.ok(!/^(up to )?0$/.test(page.level ?? ''), id);
  }
  // A check that rates higher elsewhere shows it as the board does.
  assert.equal(explainPage('en', 'gpu.hags').level, 'up to 3');
});

test('the page of a check leads with the problem it is there for', () => {
  const xmp = explainPage('en', 'A.xmp');
  assert.match(xmp.description, /rated for .* but/);
  assert.ok(xmp.gaps && xmp.outcomes.some((x) => x.status === 'OK'));
  assert.match(explainPage('en', 'F20.vrr').description, /supports variable refresh, but G-SYNC is off/);
});

test('the sources are the ones of the page file', () => {
  assert.ok(sourceLines('en', 'A.xmp').every((line) => line.startsWith('https://')));
});
