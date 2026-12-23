// The sounds against stand-ins for the browser's audio, storage and record of clicks.
import { test } from 'node:test';
import assert from 'node:assert/strict';

let notes = 0;
let allowed = false;
const param = { value: 0, setValueAtTime() {}, linearRampToValueAtTime() {}, exponentialRampToValueAtTime() {} };
const node = { frequency: param, gain: param, connect: (to: unknown) => to, start: () => notes++, stop() {} };

class FakeAudioContext {
  currentTime = 0;
  destination = {};
  // A browser lets a new context run only after a click or a key on the page.
  state = allowed ? 'running' : 'suspended';
  async resume() {
    if (allowed) this.state = 'running';
  }
  createOscillator = () => node;
  createGain = () => node;
}

test('with sound kept on from an earlier visit, a chime before the first click is dropped, not saved up', async () => {
  const activation = { hasBeenActive: false };
  Object.defineProperty(globalThis, 'localStorage', { value: { getItem: () => 'on', setItem() {} }, configurable: true });
  Object.defineProperty(globalThis, 'navigator', { value: { userActivation: activation }, configurable: true });
  Object.defineProperty(globalThis, 'AudioContext', { value: FakeAudioContext, configurable: true });
  const { chime } = await import('./sound.ts');

  chime();
  chime();
  assert.equal(notes, 0);

  allowed = activation.hasBeenActive = true;
  chime();
  assert.equal(notes, 2);
});
