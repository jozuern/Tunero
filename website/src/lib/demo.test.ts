import { test } from 'node:test';
import assert from 'node:assert/strict';
import { tweakGroups } from '../desktop/app/tweakGroups.ts';
import { buildDemo, scenario } from './demo.ts';
import { checkConstant, checkImpacts, inboxAppReinstall, plainText, tweak, tweakFixes } from './repo.ts';

for (const lang of ['en', 'de'] as const) {
  test(`the scenario resolves in ${lang}`, () => {
    const demo = buildDemo(lang);
    assert.equal(demo.findings.length, 4);
    assert.equal(demo.sets.length, 4);
    assert.equal(demo.apps.length, 6);
    assert.equal(demo.startup.length, 9);
    assert.equal(demo.startupThreshold, checkConstant('F16.startupPrograms', 'Threshold'));
    assert.ok(demo.startup.length > demo.startupThreshold);
    for (const item of [...demo.findings, ...demo.tweaks, ...demo.apps, ...demo.startup]) assert.ok(item.title && item.plain, item.id);
    for (const item of [...demo.tweaks, ...demo.findings, ...demo.startup.map((s) => s.change!)]) assert.ok(item.notice, item.title);
  });
}

test('finding ratings are ones the check code can give', () => {
  for (const f of buildDemo('en').findings) assert.ok(checkImpacts(f.id).includes(f.impact), f.id);
});

test('tweak ratings and writes come from the catalog', () => {
  for (const t of buildDemo('en').tweaks) {
    if (t.id !== 'power.turboRestore') assert.equal(t.impact, tweak(t.id).impact, t.id);
    assert.equal(t.writes.length, tweak(t.id).actions.length, t.id);
  }
});

test('the turbo finding is fixed by the tweak the catalog says fixes it', () => {
  const demo = buildDemo('en');
  const turbo = demo.findings.find((f) => f.id === 'F6.turbo')!;
  assert.equal(turbo.fix, 'tweak');
  assert.equal(turbo.tweak, 'power.turboRestore');
  assert.ok(tweakFixes('power.turboRestore').includes('F6.turbo'));
  assert.ok(demo.tweaks.some((t) => t.id === 'power.turboRestore'));
});

test('on the demo PC turbo restore takes the rating the catalog gives it when turbo is blocked', () => {
  const restore = buildDemo('en').tweaks.find((t) => t.id === 'power.turboRestore')!;
  assert.equal(tweak('power.turboRestore').impact, 0);
  assert.equal(restore.impact, 3);
  // The problem it fixes carries the same number.
  assert.equal(buildDemo('en').findings.find((f) => f.id === 'F6.turbo')!.impact, restore.impact);
  assert.match(restore.ratingReason ?? '', /boost is blocked on this PC/);
});

test('power plan values are shown in words, without a registry dive', () => {
  const restore = buildDemo('en').tweaks.find((t) => t.id === 'power.turboRestore')!;
  assert.deepEqual(
    restore.writes.map((w) => [w.where, w.from, w.to, w.registry]),
    [
      ['Power plan, plugged in: Maximum processor state', '99 %', '100 %', false],
      ['Power plan, plugged in: Processor performance boost mode', 'Disabled', 'Aggressive', false],
    ],
  );
  const suggestions = buildDemo('en').tweaks.find((t) => t.id === 'privacy.suggestionsOff')!;
  assert.equal(suggestions.writes[0].registry, true);
});

test('writes show the demo PC value before and the catalog value after', () => {
  const tweaks = buildDemo('en').tweaks;
  const suggestions = tweaks.find((t) => t.id === 'privacy.suggestionsOff')!;
  assert.equal(suggestions.writes[0].where, 'HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager\\SubscribedContent-338389Enabled');
  assert.deepEqual([suggestions.writes[0].from, suggestions.writes[0].to], ['1', '0']);
  const recommended = tweaks.find((t) => t.id === 'personalize.startRecommendedOff')!;
  assert.match(recommended.writes[0].where, /^HKLM\\SOFTWARE\\Policies\\/);
  assert.deepEqual([recommended.writes[0].from, recommended.writes[0].to], ['not set', '1']);
});

test('the sets leave out what does not fit the demo PC', () => {
  const demo = buildDemo('en');
  const ids = demo.sets.flatMap((s) => [...s.tweaks, ...s.more]);
  // Only on Enterprise and Education; only while UCPD does not protect the value.
  assert.ok(!ids.includes('privacy.consumerFeaturesOff'));
  assert.ok(!ids.includes('background.widgetsOff'));
  for (const id of ids) assert.ok(demo.tweaks.some((t) => t.id === id), id);
  for (const t of demo.tweaks) assert.doesNotMatch(t.summary, /only on Enterprise and Education/, t.id);
  // The set for games comes first on a PC for games.
  assert.equal(demo.sets[0].id, 'games');
});

test('what Windows ships with is already set, and nothing else is', () => {
  const set = buildDemo('en').tweaks.filter((t) => t.alreadySet).map((t) => t.id);
  assert.deepEqual(set.sort(), ['gpu.gameMode', 'storage.trimOn']);
});

test('the catalog decides what Tunero recommends on the demo PC', () => {
  const recommended = buildDemo('en').tweaks.filter((t) => t.recommended).map((t) => t.id);
  assert.deepEqual(recommended.sort(), ['gpu.windowedOptimizations', 'input.mouseAccelOff', 'power.turboRestore']);
});

test('what works only after a sign-out changes nothing on the desktop at once', () => {
  for (const t of buildDemo('en').tweaks) if (t.signOut) assert.equal(t.effect, 'none', t.id);
});

test('a startup program is turned off where Windows keeps that, under its own name', () => {
  const [first] = buildDemo('en').startup;
  assert.equal(first.change!.plain, `${plainText('startup.off', 'en').title}: ${first.title}`);
  assert.match(first.writes[0].where, /StartupApproved\\Run\\/);
  assert.deepEqual([first.writes[0].from, first.writes[0].to], ['Enabled', 'Disabled']);
});

test('the symptoms name what the scan found for them', () => {
  const symptoms = buildDemo('en').symptoms;
  assert.deepEqual(symptoms.find((s) => s.id === 'slowStart')!.found, ['F16.startupPrograms']);
  for (const s of symptoms) for (const step of s.steps) assert.ok(!s.found.includes(step.id), step.id);
});

test('an unknown id fails the build', () => {
  assert.throws(() => buildDemo('en', { ...scenario, effects: { ...scenario.effects, 'nothing.here': 'turbo' } }));
  assert.throws(() => buildDemo('en', { ...scenario, symptoms: ['nothing'] }));
});

test('the full view groups the tweaks as the app does', () => {
  const { tweaks } = buildDemo('en');
  const groups = tweakGroups(tweaks);
  assert.deepEqual(groups.map((g) => g.key), ['Tweaks_GroupRecommended', 'Tweaks_GroupGames', 'Tweaks_SectionPerformance', 'Tweaks_SectionBackground', 'Tweaks_SectionPrivacy', 'Tweaks_SectionDesktop']);
  assert.equal(groups.flatMap((g) => g.items).length, tweaks.length);
  assert.ok(groups[0].items.every((t) => t.recommended) && groups[1].items.every((t) => t.impact > 0));
  for (const g of groups) assert.deepEqual(g.items.map((t) => t.impact), g.items.map((t) => t.impact).sort((a, b) => b - a), g.key);
});

test('every demo app can be installed again from the Microsoft Store', () => {
  for (const id of scenario.apps) assert.equal(inboxAppReinstall(id), 'store', id);
});
