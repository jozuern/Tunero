import { test } from 'node:test';
import assert from 'node:assert/strict';
import { initial, apply, undo, undoAll, undoable, clutter, isActive, serialize, deserialize, allChanges, turnedOff, tally, findingChange, changeWords, improvements, nameOf, type Change } from './demo-state.ts';
import type { Demo } from './demo.ts';

const item = (id: string, effect: string) => ({ id, title: id, plain: `plain ${id}`, notice: '', summary: '', impact: 0, basis: 'situational', writes: [], effect });
const demo = {
  checksRun: 50,
  findings: [{ ...item('F1.refresh', 'refresh-rate'), fix: 'apply' }, { ...item('F16.startupPrograms', 'tray'), fix: 'startup' }],
  tweaks: [item('a', 'tips-toasts'), item('b', 'start-recommended')],
  apps: [item('app1', 'start-app')],
  startup: [item('s1', 'tray'), item('s2', 'tray')],
} as unknown as Demo;

const tweakA: Change = { kind: 'tweak', id: 'a' };
const tweakB: Change = { kind: 'tweak', id: 'b' };

test('allChanges holds the fixable finding, tweaks, apps and startup entries, not the startup finding', () => {
  assert.deepEqual(allChanges(demo).map((c) => `${c.kind}:${c.id}`), ['finding:F1.refresh', 'tweak:a', 'tweak:b', 'app:app1', 'startup:s1', 'startup:s2']);
});

test('applying twice keeps one entry', () => {
  const state = apply(apply(initial(), [tweakA]), [tweakA]);
  assert.deepEqual(state.applied, [tweakA]);
});

test('undo removes one change', () => {
  assert.deepEqual(undo(apply(initial(), [tweakA, tweakB]), tweakA).applied, [tweakB]);
});

test('undoAll returns the steps newest first and clears applied', () => {
  const result = undoAll(apply(apply(initial(), [tweakA]), [tweakB]));
  assert.deepEqual(result.steps, [tweakB, tweakA]);
  assert.deepEqual(result.state.applied, []);
});

test('applying during a rewind leaves exactly the new apply', () => {
  const rewinding = undoAll(apply(initial(), [tweakA, tweakB])).state;
  assert.deepEqual(apply(rewinding, [tweakB]).applied, [tweakB]);
});

test('clutter falls from 1 to 0 with every apply', () => {
  let state = initial();
  let last = clutter(state, demo);
  assert.equal(last, 1);
  for (const change of allChanges(demo)) {
    state = apply(state, [change]);
    const now = clutter(state, demo);
    assert.ok(now < last);
    last = now;
  }
  assert.equal(last, 0);
});

test('an effect shows while any of its changes is not applied', () => {
  const s1: Change = { kind: 'startup', id: 's1' };
  const s2: Change = { kind: 'startup', id: 's2' };
  assert.equal(isActive(initial(), demo, 'tray'), true);
  assert.equal(isActive(apply(initial(), [s1]), demo, 'tray'), true);
  assert.equal(isActive(apply(initial(), [s1, s2]), demo, 'tray'), false);
});

test('findingChange: a Fix changes the finding itself, the tweak behind it, or nothing (the startup finding)', () => {
  const [apply, startup] = demo.findings;
  assert.deepEqual(findingChange(apply), { kind: 'finding', id: 'F1.refresh' });
  assert.equal(findingChange(startup), null);
  assert.deepEqual(findingChange({ ...apply, id: 'F6.turbo', fix: 'tweak', tweak: 'a' }), tweakA);
});

test('deserialize leaves out saved changes the demo no longer has', () => {
  const saved = serialize({ ...initial(), applied: [tweakA, { kind: 'tweak', id: 'renamed' }, { kind: 'startup', id: 's2' }, { kind: 'app', id: 'gone' }] });
  assert.deepEqual(deserialize(saved, demo).applied, [tweakA, { kind: 'startup', id: 's2' }]);
  // Without a demo nothing is checked against one.
  assert.equal(deserialize(saved).applied.length, 4);
});

test('deserialize falls back to the initial state', () => {
  assert.deepEqual(deserialize(null), initial());
  assert.deepEqual(deserialize('garbage'), initial());
  assert.deepEqual(deserialize('{"applied":[{"kind":"evil","id":1}]}'), initial());
});

test('serialize round trip keeps applied, scanned, bootSeen, window and view', () => {
  const state = { ...apply(initial(), [tweakA]), scanned: true, bootSeen: true, window: 'settings' as const, view: 'full' as const };
  assert.deepEqual(deserialize(serialize(state)), state);
});

test('undoAll leaves removed apps removed: the app cannot undo a removal, the Store reinstalls', () => {
  const app: Change = { kind: 'app', id: 'app1' };
  const result = undoAll(apply(initial(), [tweakA, app, tweakB]));
  assert.deepEqual(result.steps, [tweakB, tweakA]);
  assert.deepEqual(result.state.applied, [app]);
});

test('undoable lists what the Changes page can undo, without removed apps', () => {
  const app: Change = { kind: 'app', id: 'app1' };
  assert.deepEqual(undoable(apply(initial(), [tweakA, app])), [tweakA]);
});

test('turnedOff lists the effects a step ends, not those another change still keeps up', () => {
  const before = initial();
  assert.deepEqual(turnedOff(before, apply(before, [tweakA]), demo), ['tips-toasts']);
  // One of two startup entries off: the tray still shows the other.
  assert.deepEqual(turnedOff(before, apply(before, [{ kind: 'startup', id: 's1' }]), demo), []);
  const one = apply(before, [{ kind: 'startup', id: 's1' }]);
  assert.deepEqual(turnedOff(one, apply(one, [{ kind: 'startup', id: 's2' }]), demo), ['tray']);
});

test('tally counts what is applied, by kind', () => {
  const state = apply(initial(), [tweakA, { kind: 'finding', id: 'F1.refresh' }, { kind: 'app', id: 'app1' }, { kind: 'startup', id: 's2' }]);
  assert.deepEqual(tally(state, demo), { problems: 1, tweaks: 1, startup: 1, apps: 1 });
});

test('tally counts a problem fixed by its tweak', () => {
  const withTurbo = { ...demo, findings: [...demo.findings, { ...item('F6.turbo', 'none'), fix: 'tweak', tweak: 'b' }] } as unknown as Demo;
  assert.equal(tally(apply(initial(), [tweakB]), withTurbo).problems, 1);
});

test('a session from before the two views opens in the simple one', () => {
  const { view: _view, ...old } = { ...apply(initial(), [tweakA]), scanned: true };
  const state = deserialize(JSON.stringify(old), demo);
  assert.equal(state.view, 'simple');
  assert.deepEqual(state.applied, [tweakA]);
  assert.deepEqual(deserialize(JSON.stringify({ ...old, view: 'everything' })), initial());
});

test('settings that show nowhere on the desktop do not keep it cluttered', () => {
  const more = { ...demo, tweaks: [...demo.tweaks, item('quiet', 'none')] } as unknown as Demo;
  const all = allChanges(more).filter((c) => c.id !== 'quiet');
  assert.equal(clutter(apply(initial(), all), more), 0);
  assert.equal(clutter(apply(initial(), [{ kind: 'tweak', id: 'quiet' }]), more), 1);
});

test('what Windows ships with is no change', () => {
  const set = { ...demo, tweaks: [{ ...item('a', 'none'), alreadySet: true }] } as unknown as Demo;
  assert.ok(!allChanges(set).some((c) => c.id === 'a'));
});

test('improvements are the fixes and the recommended tweaks, each once and the strongest first', () => {
  const pc = {
    ...demo,
    findings: [{ ...item('A.xmp', 'none'), impact: 3, fix: 'own' }, { ...item('F6.turbo', 'none'), impact: 4, fix: 'tweak', tweak: 'a' }, { ...item('F1.refresh', 'refresh-rate'), impact: 5, fix: 'apply' }],
    tweaks: [{ ...item('b', 'none'), impact: 1, recommended: true }, { ...item('a', 'none'), impact: 4, recommended: true }],
  } as unknown as Demo;
  assert.deepEqual(improvements(pc).map((c) => `${c.kind}:${c.id}`), ['finding:F1.refresh', 'tweak:a', 'tweak:b']);
});

test('a change has its everyday name in the simple view and its exact one in the full view', () => {
  const words = { title: 'exact', plain: 'everyday', notice: '' };
  assert.equal(nameOf(words, 'simple'), 'everyday');
  assert.equal(nameOf(words, 'full'), 'exact');
  // A finding is a problem; its change has a name of its own.
  const pc = { ...demo, findings: [{ ...item('F1.refresh', 'refresh-rate'), fix: 'apply', change: words }] } as unknown as Demo;
  assert.equal(changeWords(pc, { kind: 'finding', id: 'F1.refresh' }).title, 'exact');
  assert.equal(changeWords(pc, tweakA).title, 'a');
});
