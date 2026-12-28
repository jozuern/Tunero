import { test } from 'node:test';
import assert from 'node:assert/strict';
import { undoTest } from './undo-test.ts';

test('the numbers of the undo test come from the test plan', () => {
  const run = undoTest();
  assert.match(run.date, /^\d{4}-\d\d-\d\d$/);
  assert.ok(run.applied > 100 && run.values > 100);
  assert.ok(run.later.date > run.date);
  assert.ok(run.later.applied > run.applied && run.later.values > 100);
});

test('a test plan that says something else stops the build', () => {
  assert.throws(() => undoTest('nothing of it'), /undo test page/);
});
