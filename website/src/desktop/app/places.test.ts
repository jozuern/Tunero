import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { places } from './places.ts';

const registry = readFileSync(new URL('../../../../src/Optimizer.App/Views/PlaceRegistry.cs', import.meta.url), 'utf8');

/** The places as the app lists them: "new(Place.X, name, icon, level, footer, line, ...)" with a "new(name, page, tab, level)" per section. */
const inApp = registry
  .slice(registry.indexOf('All =\n') === -1 ? registry.indexOf('All =\r\n') : registry.indexOf('All =\n'), registry.indexOf('public static PlaceInfo Of'))
  .split(/new\(Place\./)
  .slice(1)
  .map((text) => {
    const [, id, label, level, footer, line] = text.match(/^(\w+), "(\w+)", SymbolRegular\.\w+, (\w+), Footer: (\w+), LineBefore: (\w+)/)!;
    const sections = [...text.matchAll(/new\("(\w+)", Page\.\w+, [^,]+, (\w+)/g)].map(([, title, level]) => ({ title, full: level === 'Full' }));
    return { page: id![0]!.toLowerCase() + id!.slice(1), label, full: level === 'Full', footer: footer === 'true', line: line === 'true', sections };
  });

test('the rail has the places of the app, in its order and its views', () => {
  assert.equal(inApp.length, 12);
  assert.deepEqual(
    places.map((p) => ({ page: p.page, label: p.label, full: Boolean(p.full), footer: Boolean(p.footer), line: Boolean(p.line) })),
    inApp.map(({ sections: _sections, ...place }) => place),
  );
});

test('each place names the sections the app has there', () => {
  for (const [i, place] of places.entries()) {
    const own = place.sections.filter((s) => !s.card);
    assert.deepEqual(
      own.map((s) => Boolean(s.full)),
      inApp[i]!.sections.map((s) => s.full),
      place.page,
    );
    // What the demo plays has its page's title; the rest is named as in the app.
    own.forEach((section, n) => section.live || assert.equal(section.title, inApp[i]!.sections[n]!.title));
  }
});
