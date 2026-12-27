// "Watch Tunero fix it": the clicks a visitor would make, in the order the app's places offer them. The desktop plays
// them with a cursor on the real buttons (data-auto holds each one's target), so nothing happens that a click could not
// do. Every step ends in the window that asks before a change.
import type { Demo } from './demo.ts';
import { apply, improvements, isApplied, type Change, type DemoState, type View } from './demo-state.ts';

export type AutoPage = 'overview' | 'tweaks' | 'startup' | 'apps';

export interface AutoStep {
  page: AutoPage;
  /** The view that offers these buttons, where only one does. */
  view?: View;
  /** The data-auto values of the buttons the step clicks, before the window asks. */
  clicks: string[];
  /** What the window then changes. */
  changes: Change[];
}

/** The button that agrees in the window, and the one that closes its result. */
export const sheetGo = 'sheet:go';
export const sheetClose = 'sheet:close';

export function autoplayPlan(start: DemoState, demo: Demo): AutoStep[] {
  const steps: AutoStep[] = [];
  let state = start;
  const add = (step: AutoStep) => {
    const fresh = step.changes.filter((change) => !isApplied(state, change));
    if (fresh.length === 0) return;
    steps.push({ ...step, changes: fresh });
    state = apply(state, fresh);
  };

  add({ page: 'overview', clicks: ['improve'], changes: improvements(demo) });

  // The sets that change something the desktop shows: all of the set at once, then the switches of what goes further.
  const tweak = (id: string) => demo.tweaks.find((t) => t.id === id)!;
  const change = (id: string): Change => ({ kind: 'tweak', id });
  const seen = (id: string) => tweak(id).effect !== 'none' && !isApplied(state, change(id));
  for (const set of demo.sets) {
    let clicks = [`set:${set.id}`];
    if (set.tweaks.some(seen)) {
      add({ page: 'tweaks', view: 'simple', clicks: [...clicks, `all:${set.id}`], changes: set.tweaks.filter((id) => !tweak(id).alreadySet).map(change) });
      clicks = [];
    }
    for (const id of set.more.filter(seen)) {
      add({ page: 'tweaks', view: 'simple', clicks: [...clicks, `tweak:${id}`], changes: [change(id)] });
      clicks = [];
    }
  }

  // Several startup programs at once are a matter of the full view, as in the app.
  const startup = demo.startup.map((s): Change => ({ kind: 'startup', id: s.id }));
  add({ page: 'startup', view: 'full', clicks: ['startup:all', 'startup:off'], changes: startup });

  const apps = demo.apps.map((a): Change => ({ kind: 'app', id: a.id }));
  const installed = apps.filter((a) => !isApplied(state, a));
  add({ page: 'apps', clicks: [...installed.map((a) => `app:${a.id}`), 'apps:remove'], changes: apps });
  return steps;
}
