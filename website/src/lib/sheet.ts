// The one window every change goes through, as in the app (Views/ConfirmWindow.xaml, ViewModels/ChangeSheet.cs): it asks,
// shows how far the changes are and then the result, each row with its mark. This is what it knows; the demo app draws it
// (desktop/app/ChangeSheet.svelte) and the store runs it.
import type { Demo } from './demo.ts';
import { isApplied, itemOf, type Change, type DemoState } from './demo-state.ts';

/** What the window is asked for. */
export interface SheetRequest {
  /** remove takes apps away, which the app asks for in a small window without a result. */
  kind: 'apply' | 'undo' | 'remove';
  changes: Change[];
  /** The heading and the text of a window for several changes; one change is headed by its own name. */
  title?: string;
  text?: string;
  /** Changes Tunero recommends here: the result calls them improved, not only changed. */
  improves?: boolean;
}

export interface Sheet extends SheetRequest {
  phase: 'ask' | 'running' | 'done';
  /** The changes with a tick, as "kind:id". */
  ticked: string[];
  /** Nothing was changed before it: Tunero creates its restore point first. */
  first: boolean;
}

/** What stands in front of a row once the window no longer asks. */
export type Mark = 'waiting' | 'running' | 'done' | 'undone';

export const changeKey = (change: Change) => `${change.kind}:${change.id}`;

/** The window for a request, with everything ticked that is still to do; null when nothing is. */
export function openSheet(request: SheetRequest, state: DemoState): Sheet | null {
  const changes = request.changes.filter((change) => isApplied(state, change) === (request.kind === 'undo'));
  if (changes.length === 0) return null;
  return { ...request, changes, phase: 'ask', ticked: changes.map(changeKey), first: request.kind === 'apply' && state.applied.length === 0 };
}

export const tickedChanges = (sheet: Sheet) => sheet.changes.filter((change) => sheet.ticked.includes(changeKey(change)));

/** Whether a change of the window is where the window wants it. */
const reached = (sheet: Sheet, change: Change, state: DemoState) => isApplied(state, change) === (sheet.kind !== 'undo');

/** How many of the ticked changes are done. */
export const doneCount = (sheet: Sheet, state: DemoState) => tickedChanges(sheet).filter((change) => reached(sheet, change, state)).length;

/** The mark of a row while the changes run and after: they run from the top, so the first one not done is the one at work. */
export function markOf(sheet: Sheet, change: Change, state: DemoState): Mark {
  if (reached(sheet, change, state)) return 'done';
  if (sheet.phase === 'done') return 'undone';
  const next = tickedChanges(sheet).find((c) => !reached(sheet, c, state));
  return next && changeKey(next) === changeKey(change) ? 'running' : 'waiting';
}

/** The parts of Windows that look different after these changes, each once: 'Taskbar', 'Start'. */
export const looksOf = (demo: Demo, changes: Change[]) => [...new Set(changes.flatMap((change) => itemOf(demo, change).looks ?? []))];

/** The changes among these that work only after the next sign-in. */
export const afterSignOut = (demo: Demo, changes: Change[]) => changes.filter((change) => itemOf(demo, change).signOut);
