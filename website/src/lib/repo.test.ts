import { test } from 'node:test';
import assert from 'node:assert/strict';
import { counts, checkTitles, checkImpacts, checkConstant, tweak, doc, inboxApp, changelog, appString, tweakCategory } from './repo.ts';

test('the check pages match the README count', () => {
  assert.equal(checkTitles('en').length, counts.checks);
  assert.equal(checkTitles('de').length, counts.checks);
});

test('checkImpacts reads every rating a check can give', () => {
  assert.ok(checkImpacts('F1.refresh').includes(5));
  assert.deepEqual(checkImpacts('F16.startupPrograms'), [1]);
  assert.deepEqual(checkImpacts('A.xmp'), [1, 3]);
  assert.throws(() => checkImpacts('F99.nothing'));
});

test('checkConstant reads an integer constant of a check', () => {
  assert.equal(checkConstant('F16.startupPrograms', 'Threshold'), 8);
  assert.throws(() => checkConstant('F16.startupPrograms', 'Nothing'));
  assert.throws(() => checkConstant('F99.nothing', 'Threshold'));
});

test('tweak reads rating and actions from the catalog', () => {
  const t = tweak('privacy.suggestionsOff');
  assert.equal(t.impact, 0);
  assert.equal(t.basis, 'situational');
  assert.ok(t.actions.length >= 7);
  assert.throws(() => tweak('nothing.here'));
});

test('doc picks the summary block of a status and fills placeholders', () => {
  assert.match(doc('F16.startupPrograms', 'en', { status: 'Info', vars: { count: '9' } }).summary, /^9 programs from other vendors/);
  assert.match(doc('F16.startupPrograms', 'de', { status: 'Info', vars: { count: '9' } }).summary, /^9 Programme/);
  const refresh = doc('F1.refresh', 'en', { status: 'Problem', vars: { display: 'Display 1', current: '60', max: '144' } });
  assert.match(refresh.summary, /^Display 1 runs at 60 Hz, but Windows offers up to 144 Hz/);
  assert.doesNotMatch(refresh.summary, /\{\{|\[\d\]/);
});

test('doc of a tweak page has title, summary and sources', () => {
  const d = doc('privacy.suggestionsOff', 'en');
  assert.ok(d.title.length > 0);
  assert.ok(d.summary.length > 0 && d.summary.length <= 200);
  assert.ok(d.sources.length > 0);
});

test('inboxApp gives the display title in both languages', () => {
  assert.equal(inboxApp('Microsoft.BingWeather', 'en'), 'Weather');
  assert.equal(inboxApp('Microsoft.BingWeather', 'de'), 'Wetter');
});

test('changelog gives the newest versions first', () => {
  const entries = changelog(2);
  assert.equal(entries.length, 2);
  assert.match(entries[0].version, /^\d+\.\d+\.\d+$/);
  assert.ok(entries[0].body.length > 0);
});

test('appString reads the app texts from Strings.resx', () => {
  assert.equal(appString('Changes_UndoAll', 'en'), 'Undo all');
  assert.equal(appString('Changes_UndoAll', 'de'), 'Alles rückgängig');
  assert.equal(appString('Nav_Services', 'en'), 'Services & tasks');
  assert.throws(() => appString('Nothing_Here', 'en'));
});

test('tweakCategory gives the category label of a tweak', () => {
  assert.equal(tweakCategory('privacy.suggestionsOff', 'en'), 'Privacy');
  assert.equal(tweakCategory('privacy.suggestionsOff', 'de'), 'Datenschutz');
});
