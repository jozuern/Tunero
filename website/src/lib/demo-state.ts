// The demo's state and what follows from it, without the DOM: the desktop island renders it and animates the steps.
import type { Demo, DemoFinding, DemoItem, Effect, Words } from './demo.ts';

export type WindowId = 'tunero' | 'trust' | 'notepad' | 'settings' | 'screens';
const windowIds: WindowId[] = ['tunero', 'trust', 'notepad', 'settings', 'screens'];

export type ChangeKind = 'finding' | 'tweak' | 'app' | 'startup';
const kinds: ChangeKind[] = ['finding', 'tweak', 'app', 'startup'];

export interface Change {
  kind: ChangeKind;
  id: string;
}

/** The two views of the app: what most people need in plain words, or everything with exact names and values. */
export type View = 'simple' | 'full';

export interface DemoState {
  /** Applied changes, oldest first. */
  applied: Change[];
  scanned: boolean;
  bootSeen: boolean;
  window: WindowId | null;
  view: View;
}

export const initial = (): DemoState => ({ applied: [], scanned: false, bootSeen: false, window: null, view: 'simple' });

const same = (a: Change, b: Change) => a.kind === b.kind && a.id === b.id;

/**
 * Everything the visitor can change on the demo PC, with its effect. The startup finding is fixed by its entries, an own
 * step by nothing here, and what Windows ships with already needs no change.
 */
export function allChanges(demo: Demo): (Change & { effect: Effect })[] {
  return [
    ...demo.findings.filter((f) => f.fix === 'apply').map((f) => ({ kind: 'finding' as const, id: f.id, effect: f.effect })),
    ...demo.tweaks.filter((x) => !x.alreadySet).map((x) => ({ kind: 'tweak' as const, id: x.id, effect: x.effect })),
    ...demo.apps.map((x) => ({ kind: 'app' as const, id: x.id, effect: x.effect })),
    ...demo.startup.map((x) => ({ kind: 'startup' as const, id: x.id, effect: x.effect })),
  ];
}

export const isApplied = (state: DemoState, change: Change) => state.applied.some((a) => same(a, change));

export function apply(state: DemoState, changes: Change[]): DemoState {
  const applied = [...state.applied];
  for (const change of changes) if (!applied.some((a) => same(a, change))) applied.push({ kind: change.kind, id: change.id });
  return { ...state, applied };
}

export const undo = (state: DemoState, change: Change): DemoState => ({ ...state, applied: state.applied.filter((a) => !same(a, change)) });

/** What the Changes page can undo: everything but removed apps, which only the Microsoft Store brings back. */
export const undoable = (state: DemoState) => state.applied.filter((c) => c.kind !== 'app');

/** Undo all: the end state, and the changes in the order the rewind shows them (newest first). Removed apps stay. */
export function undoAll(state: DemoState): { state: DemoState; steps: Change[] } {
  return { state: { ...state, applied: state.applied.filter((c) => c.kind === 'app') }, steps: undoable(state).reverse() };
}

/**
 * How cluttered the demo PC is: 1 with nothing applied, 0 once everything that shows on the desktop is. Settings whose
 * effect lies elsewhere in Windows (the advertising ID) do not count: nobody has to turn on all of them to be done.
 */
export function clutter(state: DemoState, demo: Demo): number {
  const all = allChanges(demo).filter((c) => c.effect !== 'none');
  return all.length === 0 ? 0 : 1 - all.filter((c) => isApplied(state, c)).length / all.length;
}

/** An effect shows while any of the changes behind it is not applied. */
export function isActive(state: DemoState, demo: Demo, effect: Effect): boolean {
  return allChanges(demo).some((c) => c.effect === effect && !isApplied(state, c));
}

/** The effects one step ends: shown before it, gone after it. */
export function turnedOff(before: DemoState, after: DemoState, demo: Demo): Effect[] {
  const effects = [...new Set(allChanges(demo).map((c) => c.effect))].filter((e) => e !== 'none');
  return effects.filter((e) => isActive(before, demo, e) && !isActive(after, demo, e));
}

/**
 * The change that solves a finding, as in the app: its own for an `apply` fix, the tweak behind it for a `tweak` fix,
 * none for the startup finding (the Startup page does it) and for a step only the owner of the PC can take.
 */
export function findingChange(f: DemoFinding): Change | null {
  if (f.fix === 'apply') return { kind: 'finding', id: f.id };
  if (f.fix === 'tweak' && f.tweak) return { kind: 'tweak', id: f.tweak };
  return null;
}

/** The item a change is about. */
export function itemOf(demo: Demo, change: Change): DemoItem {
  const list: DemoItem[] = { finding: demo.findings, tweak: demo.tweaks, app: demo.apps, startup: demo.startup }[change.kind];
  const item = list.find((x) => x.id === change.id);
  if (!item) throw new Error(`The demo PC has no ${change.kind} ${change.id}`);
  return item;
}

/** What a change is called: the exact name in the full view, everyday words in the simple one. */
export const nameOf = (words: Words, view: View) => (view === 'full' ? words.title : words.plain);
export const changeWords = (demo: Demo, change: Change): Words => {
  const item = itemOf(demo, change);
  return item.change ?? item;
};

/**
 * What the Overview's button improves, the strongest first: the fixes of the problems Tunero can solve, and the tweaks the
 * catalog recommends on this PC.
 */
export function improvements(demo: Demo): Change[] {
  const fixes = demo.findings.flatMap((f) => findingChange(f) ?? []);
  const tweaks = demo.tweaks.filter((x) => x.recommended).map((x): Change => ({ kind: 'tweak', id: x.id }));
  const all = [...fixes, ...tweaks.filter((x) => !fixes.some((f) => same(f, x)))];
  return all.map((change) => ({ change, impact: itemOf(demo, change).impact })).sort((a, b) => b.impact - a.impact).map((x) => x.change);
}

/** What is applied, by kind, for the end card. A problem counts as fixed by its own Fix or by the tweak that fixes it. */
export function tally(state: DemoState, demo: Demo) {
  const count = (kind: ChangeKind) => state.applied.filter((c) => c.kind === kind).length;
  const problems = demo.findings.filter((f) => {
    const change = findingChange(f);
    return change !== null && isApplied(state, change);
  }).length;
  return { problems, tweaks: count('tweak'), startup: count('startup'), apps: count('app') };
}

export const serialize = (state: DemoState) => JSON.stringify(state);

/**
 * The saved state, or the initial one when there is none or it is not one this code wrote. With `demo`, changes it no
 * longer has are left out: the session can outlive a deploy that renamed a tweak or a startup program.
 */
export function deserialize(text: string | null, demo?: Demo): DemoState {
  try {
    const data = JSON.parse(text ?? '');
    const valid =
      Array.isArray(data?.applied) &&
      data.applied.every((c: Change) => kinds.includes(c?.kind) && typeof c.id === 'string') &&
      typeof data.scanned === 'boolean' &&
      typeof data.bootSeen === 'boolean' &&
      (data.window === null || windowIds.includes(data.window)) &&
      // Not there in a session from before the two views.
      (data.view === undefined || data.view === 'simple' || data.view === 'full');
    if (!valid) return initial();
    const known = demo ? allChanges(demo) : null;
    const applied = (data.applied as Change[])
      .map((c) => ({ kind: c.kind, id: c.id }))
      .filter((c) => !known || known.some((k) => same(k, c)));
    return { applied, scanned: data.scanned, bootSeen: data.bootSeen, window: data.window, view: data.view ?? 'simple' };
  } catch {
    return initial();
  }
}
