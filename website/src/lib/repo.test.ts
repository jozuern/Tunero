import { test } from 'node:test';
import assert from 'node:assert/strict';
import { counts, checkCount, checkImpacts, checkConstant, tweak, doc, effort, holds, inboxApp, changelog, appString, lookAreas, plainText, symptom, tweakImpactOn, tweakSection, tweakSections, tweakSets } from './repo.ts';

test('the check pages match the README count', () => {
  assert.equal(checkCount('en'), counts.checks);
  assert.equal(checkCount('de'), counts.checks);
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
  assert.equal(appString('Nav_Tweaks', 'en'), 'Windows tweaks');
  assert.throws(() => appString('Nothing_Here', 'en'));
});

test('tweakSection gives the section of the app a tweak stands in', () => {
  assert.deepEqual(tweakSections.map((s) => s.key), ['performance', 'network', 'background', 'privacy', 'security', 'desktop', 'browser']);
  assert.equal(tweakSection('privacy.suggestionsOff'), 'privacy');
  assert.equal(tweakSection('input.mouseAccelOff'), 'performance');
  assert.throws(() => tweakSection('nothing.here'));
});

test('plainText gives the everyday words of a tweak, a check and a change', () => {
  for (const id of ['A.xmp', 'privacy.suggestionsOff', 'fix.refreshRate']) {
    const [en, de] = [plainText(id, 'en'), plainText(id, 'de')];
    assert.ok(en.title && en.notice && de.title && de.notice, id);
    assert.notEqual(en.title, de.title, id);
  }
  assert.throws(() => plainText('nothing.here', 'en'));
});

test('tweakSets lists the sets of the simple view with tweaks the catalog has', () => {
  const sets = tweakSets('en');
  assert.deepEqual(sets.map((s) => s.id).sort(), ['ads', 'calm', 'games', 'privacy']);
  for (const set of sets) for (const id of [...set.tweaks, ...set.more]) assert.ok(tweak(id), id);
});

test('holds reads the conditions of the catalog', () => {
  const facts = { 'os.build': 26300, 'gpu.hasDiscrete': true, 'os.edition': 'Professional' };
  assert.equal(holds({ fact: 'os.build', gte: 26100 }, facts), true);
  assert.equal(holds({ fact: 'os.edition', in: ['Enterprise', 'Education'] }, facts), false);
  assert.equal(holds({ all: [{ fact: 'gpu.hasDiscrete', eq: true }, { not: { fact: 'os.build', gte: 30000 } }] }, facts), true);
  assert.throws(() => holds({ fact: 'nobody.said', eq: true }, facts), /nobody\.said/);
});

test('a rating for some PCs counts only where its condition holds', () => {
  assert.equal(tweakImpactOn('power.turboRestore', { 'finding.F6.turbo.problem': true }, 'en')?.impact, 3);
  assert.equal(tweakImpactOn('power.turboRestore', { 'finding.F6.turbo.problem': false }, 'en'), undefined);
});

test('a page with a text for each goal gives the one for games', () => {
  const { summary } = doc('F6.turbo', 'en', { status: 'Problem' });
  assert.match(summary, /CPU-limited games lose speed/);
  assert.doesNotMatch(summary, /:::|Demanding tasks/);
});

test('symptom names the pages of its checks and tweaks', () => {
  const slow = symptom('slowStart', 'de');
  assert.ok(slow.title && slow.examples && slow.sentence);
  assert.ok(slow.steps.some((step) => step.page === '/de/checks/F16.startupPrograms/'));
  assert.throws(() => symptom('nothing', 'en'));
});

test('effort and lookAreas read what the app says and shows about a change', () => {
  assert.match(effort('A.xmp', 'en') ?? '', /BIOS.*minutes/);
  assert.deepEqual(lookAreas('personalize.startRecommendedOff'), ['Start']);
  assert.equal(lookAreas('privacy.advertisingIdOff'), undefined);
});
