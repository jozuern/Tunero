// The project's typography rule for the site's text and code: no en or em dashes, bullets, middle dots or ellipsis
// characters, no "(s)" plurals. DocLintTests checks the same in the app's build, but a push that changes only website/
// is published on the app build of the commit before it (pages.yml), so the site has to check its own sources too.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';

const banned = /[\u2013\u2014\u2022\u00b7\u2026]|\p{L}\((?:s|e|en|n|es)\)/gu;
const src = join(import.meta.dirname, '..');

test('no file of the site has banned typography', () => {
  const files = readdirSync(src, { recursive: true, encoding: 'utf8' }).filter((file) => /\.(ts|astro|svelte)$/.test(file));
  assert.ok(files.length > 50, `only ${files.length} files found`);
  const found = files.flatMap((file) =>
    readFileSync(join(src, file), 'utf8')
      .split('\n')
      .flatMap((line, i) => [...line.matchAll(banned)].map((hit) => `${file}:${i + 1}: ${hit[0].length === 1 ? `U+${hit[0].codePointAt(0)!.toString(16).padStart(4, '0')}` : hit[0]}`)),
  );
  assert.deepEqual(found, []);
});

test('the rule finds each banned character and plural', () => {
  for (const text of ['a \u2013 b', 'a \u2014 b', '\u2022 a', 'a \u00b7 b', 'a\u2026', `value${'(s)'}`, `\u00c4nderung${'(en)'}`]) assert.ok(text.match(banned), text);
  assert.equal('f(x) (n) a, b'.match(banned), null);
});
