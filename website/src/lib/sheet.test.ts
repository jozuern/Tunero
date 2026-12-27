import { test } from 'node:test';
import assert from 'node:assert/strict';
import { apply, initial, undo, type Change } from './demo-state.ts';
import { afterSignOut, changeKey, doneCount, looksOf, markOf, openSheet, tickedChanges, type Sheet } from './sheet.ts';
import type { Demo } from './demo.ts';

const a: Change = { kind: 'tweak', id: 'a' };
const b: Change = { kind: 'tweak', id: 'b' };
const c: Change = { kind: 'startup', id: 'c' };

test('the window lists what is still to do, all of it ticked', () => {
  const sheet = openSheet({ kind: 'apply', changes: [a, b, c] }, apply(initial(), [b]))!;
  assert.deepEqual(sheet.changes, [a, c]);
  assert.deepEqual(tickedChanges(sheet), [a, c]);
  assert.equal(sheet.phase, 'ask');
  // Something was changed before: the restore point exists already.
  assert.equal(sheet.first, false);
  assert.equal(openSheet({ kind: 'apply', changes: [a] }, initial())!.first, true);
});

test('there is no window without anything to do', () => {
  assert.equal(openSheet({ kind: 'apply', changes: [a] }, apply(initial(), [a])), null);
  assert.equal(openSheet({ kind: 'undo', changes: [a] }, initial()), null);
});

test('a change without its tick is left out', () => {
  const sheet: Sheet = { ...openSheet({ kind: 'apply', changes: [a, b] }, initial())!, ticked: [changeKey(b)] };
  assert.deepEqual(tickedChanges(sheet), [b]);
});

test('while they run, the first one not done is the one at work', () => {
  const sheet: Sheet = { ...openSheet({ kind: 'apply', changes: [a, b, c] }, initial())!, phase: 'running' };
  const state = apply(initial(), [a]);
  assert.deepEqual([a, b, c].map((x) => markOf(sheet, x, state)), ['done', 'running', 'waiting']);
  assert.equal(doneCount(sheet, state), 1);
});

test('in the result, what was undone from there says so', () => {
  const sheet: Sheet = { ...openSheet({ kind: 'apply', changes: [a, b] }, initial())!, phase: 'done' };
  const state = undo(apply(initial(), [a, b]), a);
  assert.deepEqual([a, b].map((x) => markOf(sheet, x, state)), ['undone', 'done']);
  assert.equal(doneCount(sheet, state), 1);
});

test('an undo runs the other way: gone is done', () => {
  const applied = apply(initial(), [a, b]);
  const sheet: Sheet = { ...openSheet({ kind: 'undo', changes: [b, a] }, applied)!, phase: 'running' };
  assert.deepEqual([b, a].map((x) => markOf(sheet, x, undo(applied, b))), ['done', 'running']);
});

test('the window says what looks different and what waits for the next sign-in', () => {
  const demo = {
    findings: [],
    apps: [],
    startup: [{ id: 'c' }],
    tweaks: [{ id: 'a', looks: ['Taskbar', 'Start'], signOut: true }, { id: 'b', looks: ['Start'] }],
  } as unknown as Demo;
  assert.deepEqual(looksOf(demo, [a, b, c]), ['Taskbar', 'Start']);
  assert.deepEqual(afterSignOut(demo, [a, b, c]), [a]);
});
