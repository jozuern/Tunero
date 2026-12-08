import { test } from 'node:test';
import assert from 'node:assert/strict';
import { toastSources } from './toasts.ts';
import { toastingStartup } from './startup.ts';
import desktopEn from '../i18n/desktop-en.ts';
import type { DesktopStore } from './store.svelte.ts';
import type { Effect } from '../lib/demo.ts';

/** A store with the given startup entries turned off and the given effects gone. */
const fakeStore = (startupOff: string[], effectsGone: Effect[] = []) =>
  ({
    applied: (change: { kind: string; id: string }) => change.kind === 'startup' && startupOff.includes(change.id),
    active: (effect: Effect) => !effectsGone.includes(effect),
  }) as unknown as DesktopStore;

test('every toast the copy has comes from one source, and every source has a toast', () => {
  assert.deepEqual(toastSources(fakeStore([])).map((s) => s.key).sort(), Object.keys(desktopEn.toasts).sort());
});

test('a toast stops when the tweak or startup program behind it is off, so the strip counts what the desktop shows', () => {
  const live = (store: DesktopStore) => toastSources(store).filter((s) => s.live()).map((s) => s.key);
  assert.equal(live(fakeStore([])).length, 5);
  assert.deepEqual(live(fakeStore([toastingStartup.cloud], ['tips-toasts'])), ['feedback', 'launcher', 'updater']);
  assert.deepEqual(live(fakeStore(Object.values(toastingStartup), ['tips-toasts', 'feedback-toast'])), []);
});
