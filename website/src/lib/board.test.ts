import { test } from 'node:test';
import assert from 'node:assert/strict';
import { ratingBoard } from './board.ts';
import { counts, tweakImpacts } from './repo.ts';
import en from '../i18n/en.ts';
import de from '../i18n/de.ts';

for (const lang of ['en', 'de'] as const) {
  test(`the board (${lang}) shows every check and every tweak exactly once`, () => {
    const board = ratingBoard(lang);
    const checks = [...board.rows.flatMap((row) => row.checks.map((entry) => entry.id)), ...board.unrated.map((entry) => entry.id)];
    const tweaks = board.rows.flatMap((row) => row.tweaks.map((entry) => entry.id));
    assert.equal(checks.length, counts.checks);
    assert.equal(new Set(checks).size, counts.checks);
    assert.equal(tweaks.length, counts.tweaks);
    assert.equal(new Set(tweaks).size, counts.tweaks);
    assert.deepEqual(board.rows.map((row) => row.level), [5, 4, 3, 2, 1, 0]);
  });
}

test('checks sit in the row of their highest rating, with the lower ones noted', () => {
  const board = ratingBoard('en');
  const refresh = board.rows[0].checks.find((entry) => entry.id === 'F1.refresh');
  assert.deepEqual(refresh?.also, [0]);
  const xmp = board.rows.find((row) => row.level === 3)!.checks.find((entry) => entry.id === 'A.xmp');
  assert.deepEqual(xmp?.also, [1]);
  assert.deepEqual(board.unrated.map((entry) => [entry.id, entry.why]).sort(), [
    ['A.raptorlake', 'critical'],
    ['F21.leftovers', 'protection'],
    ['F31.memoryIntegrity', 'ownCost'],
    ['G.access', 'access'],
    ['P.autostart', 'protection'],
    ['P.exclusions', 'protection'],
    ['P.protection', 'protection'],
    ['P.remoteTools', 'protection'],
    ['P.rescue', 'protection'],
    ['P.updates', 'protection'],
  ]);
  assert.ok(board.rows.find((row) => row.level === 1)!.checks.some((entry) => entry.id === 'A.arrowlake'));
});

// The board's title and text state facts the catalog decides, so a test fails when they stop being true.
test('no tweak rates 5, and Restore processor turbo rates 3 on some PCs and 0 elsewhere', () => {
  const board = ratingBoard('en');
  assert.equal(board.rows[0].tweaks.length, 0);
  assert.ok(en.board.title.includes('No tweak') && de.board.title.includes('Kein Tweak'));
  const turbo = tweakImpacts('en').find((tweak) => tweak.id === 'power.turboRestore');
  assert.equal(turbo?.impact, 0);
  assert.equal(turbo?.higher?.impact, 3);
  // The text names the tweak as the board right below it does.
  for (const [lang, copy] of [['en', en], ['de', de]] as const) {
    const entry = ratingBoard(lang).rows.flatMap((row) => row.tweaks).find((tweak) => tweak.id === 'power.turboRestore');
    assert.ok(entry && copy.board.body(0, 0)[1].includes(entry.title), `${lang} board text does not name ${entry?.title}`);
  }
});

// The app's reasons speak of the PC it runs on ("on this PC", "is currently on"); the board states conditions instead.
test("every higher rating on the board has the site's own sentence in both languages", () => {
  const keys = new Set(tweakImpacts('en').flatMap((tweak) => (tweak.higher ? [tweak.higher.reasonKey] : [])));
  assert.ok(keys.size > 0);
  for (const copy of [en, de]) {
    assert.deepEqual(Object.keys(copy.board.when).sort(), [...keys].sort(), 'board.when holds exactly the keys in use');
    for (const key of keys) {
      const sentence = copy.board.when[key];
      assert.ok(sentence, `board.when has no ${key}`);
      assert.doesNotMatch(sentence, /this PC|this CPU|this graphics|currently|diesem PC|dieser PC|diese CPU|dieser Grafikkarte|gerade/i, key);
    }
  }
  for (const lang of ['en', 'de'] as const) {
    const copy = lang === 'en' ? en : de;
    const turbo = ratingBoard(lang).rows.flatMap((row) => row.tweaks).find((entry) => entry.id === 'power.turboRestore');
    assert.equal(turbo?.otherwise?.reason, copy.board.when['impact.turboCapped']);
  }
});

test('the trust items link only to the repository and to pages of this site', () => {
  for (const copy of [en, de]) {
    assert.equal(copy.trust.items.length, en.trust.items.length);
    assert.ok(copy.trust.items.length >= 5);
    for (const item of copy.trust.items)
      if (item.link) assert.match(item.link.href, copy === de ? /^(https:\/\/github\.com\/jozuern\/Tunero|\/de\/[a-z-]+\/$)/ : /^(https:\/\/github\.com\/jozuern\/Tunero|\/[a-z-]+\/$)/);
  }
});
