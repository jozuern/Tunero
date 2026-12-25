import { test } from 'node:test';
import assert from 'node:assert/strict';
import { leftOutGerman } from '../i18n/left-out-de.ts';
import { pageIds } from './explain.ts';
import { digest, insteadOf, leftOutIds, leftOutPage, leftOutThemes, rows } from './left-out.ts';

test('every tweak left out has a page with its reason in both languages', () => {
  const ids = leftOutIds();
  assert.ok(ids.length >= 36);
  assert.equal(ids.length, rows().length, 'notincluded.json and docs/not-included.md list the same');
  for (const lang of ['en', 'de'] as const) {
    for (const id of ids) {
      const page = leftOutPage(lang, id);
      assert.ok(page.title && page.short && (page.reason ?? page.english), `${lang} ${id}`);
      assert.ok(!/\]\(|\*\*/.test(`${page.reason ?? page.english}${page.about}`), `${lang} ${id}: Markdown left over`);
      for (const source of page.sources) assert.match(source.url, /^https:\/\//, id);
    }
    assert.equal(leftOutThemes(lang).flatMap((theme) => theme.pages).length, ids.length);
  }
});

test('sources in the text and in a column of their own become numbers', () => {
  const document = '# T\n\n## Removed in 0.4\n\n| Tweak | Why it is not included | Sources |\n|---|---|---|\n| Old (`a.b`) | No effect. | [One](https://a.example/1(v=x.10)), [Two](https://a.example/2) |\n\n## Never included\n\n| Tweak | Why it is not included |\n|---|---|\n| New | Said so ([One](https://a.example/1)). Again ([One](https://a.example/1), [Two](https://a.example/2)). |\n';
  const [old, never] = rows(document);
  assert.deepEqual([old.removed, old.sources.map((s) => s.url)], [true, ['https://a.example/1(v=x.10)', 'https://a.example/2']]);
  assert.equal(never.text, 'Said so [1]. Again [1] [2].');
  assert.equal(never.sources.length, 2);
});

test('each German reason translates the English one of today', () => {
  const english = new Map(leftOutIds().map((id) => [id, leftOutPage('en', id).about]));
  for (const [id, german] of Object.entries(leftOutGerman)) {
    assert.ok(english.has(id), `left-out-de.ts: ${id} is no longer in notincluded.json`);
    const row = rows().find((x) => digest(x.text) === german.of);
    assert.ok(row, `left-out-de.ts: the English reason of ${id} changed. Read it, correct the German text, then set its "of" to the new digest.`);
    assert.ok(leftOutPage('de', id).reason, id);
  }
});

test('a German page names the values and settings it is about, never in an English sentence', () => {
  const about = (id: string) => leftOutPage('de', id).about;
  assert.equal(about('idleDisable'), 'IDLEDISABLE');
  assert.equal(about('win32PrioritySeparation'), 'Win32PrioritySeparation');
  // The id an earlier Tunero had for it tells a visitor nothing.
  assert.equal(about('coreParkingOff'), undefined);
  assert.equal(about('tcpNoDelay'), 'TCPNoDelay');
  assert.equal(about('ipv6Off'), undefined);
  for (const id of leftOutIds()) assert.ok(!/\b(the|off|under|and|of|for|to|in|on|values?|with|through|global)\b/i.test(about(id) ?? ''), `${id}: ${about(id)}`);
  assert.equal(leftOutPage('en', 'ipv6Off').about, 'Turning off IPv6 completely');
});

test('what the app has instead exists', () => {
  for (const id of leftOutIds()) for (const page of insteadOf(id)) assert.ok(pageIds.includes(page), `${id}: ${page}`);
});
