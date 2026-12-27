import { test } from 'node:test';
import assert from 'node:assert/strict';
import { autoplayPlan } from './autoplay.ts';
import { apply, clutter, initial } from './demo-state.ts';
import { buildDemo } from './demo.ts';

const demo = buildDemo('en');
const clicks = (plan: ReturnType<typeof autoplayPlan>) => plan.flatMap((step) => step.clicks);

test('the plan improves what the scan found first, then the sets, then startup, then apps', () => {
  const plan = autoplayPlan(initial(), demo);
  assert.deepEqual(plan[0].clicks, ['improve']);
  assert.ok(plan[0].changes.some((c) => c.id === 'F1.refresh') && plan[0].changes.some((c) => c.id === 'power.turboRestore'));
  assert.deepEqual([...new Set(plan.map((s) => s.page))], ['overview', 'tweaks', 'startup', 'apps']);
  // Only the sets the desktop shows something of, and none twice.
  assert.deepEqual(clicks(plan).filter((c) => c.startsWith('set:')), ['set:ads', 'set:calm']);
  assert.ok(clicks(plan).includes('tweak:personalize.startRecommendedOff'));
});

test('several startup programs at once need the full view', () => {
  const startup = autoplayPlan(initial(), demo).filter((s) => s.page === 'startup');
  assert.deepEqual(startup.map((s) => [s.view, s.clicks]), [['full', ['startup:all', 'startup:off']]]);
});

test('after the plan nothing on the desktop is left to change', () => {
  const end = autoplayPlan(initial(), demo).reduce((state, step) => apply(state, step.changes), initial());
  assert.equal(clutter(end, demo), 0);
  assert.deepEqual(autoplayPlan(end, demo), []);
});

test('the plan skips what the visitor already changed', () => {
  const [first] = demo.apps;
  const state = apply(initial(), [{ kind: 'finding', id: 'F1.refresh' }, { kind: 'app', id: first.id }]);
  const plan = autoplayPlan(state, demo);
  assert.ok(!plan.some((s) => s.changes.some((c) => c.id === 'F1.refresh' || c.id === first.id)));
  assert.ok(!clicks(plan).includes(`app:${first.id}`));
});
