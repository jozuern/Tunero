import { test } from 'node:test';
import assert from 'node:assert/strict';
import { entryPath, find, fold, type FindEntry } from './find.ts';
import { findList } from './find-list.ts';

const lists = { en: findList('en'), de: findList('de') };
const first = (lang: 'en' | 'de', query: string) => {
  const [hit] = find(lists[lang], query);
  return hit && `${hit.k}/${hit.i}`;
};

for (const [lang, query, wanted] of [
  ['en', 'hags', 'tweak/gpu.hags'],
  ['en', 'HwSchMode', 'tweak/gpu.hags'],
  ['en', 'HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers\\HwSchMode', 'tweak/gpu.hags'],
  // Lines of a .reg file, as guides give them: a key, a key it deletes, a value.
  ['en', '[HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers]', 'tweak/gpu.hags'],
  ['en', '[-HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers]', 'tweak/gpu.hags'],
  ['en', '"HwSchMode"=dword:00000002', 'tweak/gpu.hags'],
  ['en', 'game mode', 'tweak/gpu.gameMode'],
  ['en', 'xmp', 'check/A.xmp'],
  ['en', 'win32priorityseparation', 'leftOut/win32PrioritySeparation'],
  ['en', 'core parking', 'leftOut/coreParkingOff'],
  ['de', 'spielmodus', 'tweak/gpu.gameMode'],
  ['de', 'telemetrie', 'tweak/privacy.telemetryOff'],
  ['de', 'ruhezustand', 'tweak/power.hibernateOff'],
] as const) {
  test(`"${query}" (${lang}) finds ${wanted}`, () => assert.equal(first(lang, query), wanted));
}

test('a check is found by the words of its result, which its description does not have', () => {
  assert.equal(first('en', 'above 4g decoding'), 'check/A.rebar');
  assert.equal(first('de', 'above 4g decoding'), 'check/A.rebar');
});

test('umlauts and capitals do not matter, and every word has to fit', () => {
  assert.equal(fold('Größe ÄÖÜ'), 'grosse aou');
  const entries: FindEntry[] = [
    { k: 'tweak', i: 'a', t: 'Schnellstart aus', s: '', w: '' },
    { k: 'check', i: 'b', t: 'Größe der Auslagerungsdatei', s: 'Schnell', w: '' },
  ];
  assert.deepEqual(find(entries, 'grosse').map((x) => x.i), ['b']);
  assert.deepEqual(find(entries, 'SCHNELL').map((x) => x.i), ['a', 'b']);
  assert.deepEqual(find(entries, 'schnell datei').map((x) => x.i), ['b']);
  assert.deepEqual(find(entries, '  '), []);
});

test('the list holds every page and stays small enough to load while typing', () => {
  for (const lang of ['en', 'de'] as const) {
    assert.ok(lists[lang].length > 370);
    assert.ok(JSON.stringify(lists[lang]).length < 260_000);
  }
  assert.equal(entryPath({ k: 'leftOut', i: 'mmcss' }, '/de'), '/de/left-out/mmcss/');
});
