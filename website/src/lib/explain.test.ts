import { test } from 'node:test';
import assert from 'node:assert/strict';
import { checkAbout } from '../i18n/check-about.ts';
import { changes, undoTexts } from './changes.ts';
import { checkIds, checkTheme, explainPage, pageIds, sourceLines, themes, tweakIds } from './explain.ts';
import { allTweaks, counts, read } from './repo.ts';

/** What a piece of a page says, without its tags. */
const text = (html: string) => html.split(/<[^>]*>/).join('');

for (const lang of ['en', 'de'] as const) {
  test(`every explanation page builds in ${lang}, complete`, () => {
    assert.equal(checkIds.length, counts.checks);
    assert.ok(tweakIds.length > 250);
    for (const id of pageIds) {
      const page = explainPage(lang, id);
      assert.ok(page.title && page.summary.length > 0 && page.sections.length > 0, id);
      assert.ok(page.description.length > 20 && !/\{\{|:::|\*\*|\[\d\]/.test(page.description), `${id}: ${page.description}`);
      assert.ok(page.sources.length > 0, `${id} has no source`);
      assert.ok(page.related.length >= 1, `${id} has ${page.related.length} related pages`);
      assert.ok(!page.related.some((link) => link.title === page.title), id);
      const html = JSON.stringify(page);
      // Marks of the Markdown, of the blocks and of the placeholders never reach the reader.
      assert.ok(!/:::|\{\{|\*\*|\\u0001|undefined|NaN/.test(html), `${id}: ${html.match(/.{40}(?::::|\{\{|\*\*|\\u0001|undefined|NaN).{40}/)?.[0]}`);
      for (const [, at] of html.matchAll(/#source-(\d+)/g)) assert.ok(Number(at) <= page.sources.length, `${id}: [${at}]`);
    }
  });
}

test('both languages have the same sections, results and related pages', () => {
  for (const id of pageIds) {
    const [en, de] = [explainPage('en', id), explainPage('de', id)];
    assert.deepEqual(de.sections.map((x) => x.id), en.sections.map((x) => x.id), id);
    assert.equal(de.outcomes.length, en.outcomes.length, id);
    assert.deepEqual(de.related.map((x) => x.href), en.related.map((x) => `/de${x.href}`), id);
  }
});

test('every check has a theme, and every page stands in its list once', () => {
  assert.deepEqual(checkIds.filter((id) => checkTheme(id) === 'other'), [], 'add them to checkThemes in src/lib/explain.ts');
  for (const [kind, ids] of [['check', checkIds], ['tweak', tweakIds]] as const) {
    const listed = themes('en', kind).flatMap((theme) => theme.pages.map((page) => page.id));
    assert.deepEqual([...listed].sort(), [...ids].sort());
  }
});

test('what changes is what the catalog writes, for every tweak', () => {
  for (const tweak of allTweaks) assert.ok(changes(tweak, 'en').length > 0, tweak.id);
  const page = explainPage('en', 'gpu.hags');
  assert.deepEqual(page.changes![0].items[0], { where: 'HKLM\\SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers', name: 'HwSchMode', to: '2', kind: 'DWORD', usual: undefined, code: true });
  assert.equal(explainPage('en', 'network.dnsServers').changes!.length, 5);
  // The app builds these on the PC: the page says so instead of showing nothing.
  assert.equal(explainPage('en', 'startup.runkey').changes, undefined);
  assert.deepEqual(explainPage('en', 'F1.refresh').changes, []);
});

test('a tweak that touches the start of Windows says how to get back', () => {
  const boot = allTweaks.find((tweak) => tweak.actions.some((action) => action.type === 'bcd'));
  assert.ok(boot && undoTexts(boot, 'en').some((text) => text.includes('recovery environment')));
});

test('a rating of 0 is said in words, never as a number', () => {
  for (const id of pageIds) {
    const page = explainPage('en', id);
    assert.ok(!page.facts.some((fact) => /\b0 of 5/.test(`${fact.value} ${fact.note}`)), id);
    assert.ok(!/^(up to )?0$/.test(page.level ?? ''), id);
  }
  // A check that rates higher elsewhere shows it as the board does.
  assert.equal(explainPage('en', 'gpu.hags').level, 'up to 3');
});

test('the page of a check leads with the problem it is there for', () => {
  const xmp = explainPage('en', 'A.xmp');
  assert.match(xmp.summary[0], /rated for .* but/);
  assert.ok(xmp.gaps && xmp.outcomes.some((x) => x.status === 'OK'));
  // A title that only names the subject adds nothing to the page's own; one that says what is different stays.
  assert.deepEqual(xmp.outcomes.filter((x) => x.title).map((x) => x.title), []);
  assert.equal(explainPage('en', 'F31.memoryIntegrity').outcomes.find((x) => x.status === 'OK')?.title, 'Memory integrity is off');
  assert.match(explainPage('en', 'F20.vrr').summary[0], /supports variable refresh, but G-SYNC is off/);
});

test('a description says what a check looks at, not what it found on a PC the visitor does not have', () => {
  assert.deepEqual(Object.keys(checkAbout).sort(), [...checkIds].sort(), 'src/i18n/check-about.ts has a text for each check and for nothing else');
  for (const lang of ['en', 'de'] as const) {
    const seen = new Set<string>();
    for (const id of pageIds) {
      const { description } = explainPage(lang, id);
      // No gap for a value of the PC, no line break; about as long as a search engine shows.
      assert.ok(!/[\[\]{}\n]/.test(description), `${lang}/${id}: ${description}`);
      if (!checkIds.includes(id)) continue;
      assert.ok(description.length >= 80 && description.length <= 190, `${lang}/${id}: ${description.length} characters`);
      assert.ok(!/[\u2013\u2014\u2022\u00b7\u2026]|\((s|e|n)\)/.test(description), `${lang}/${id}: ${description}`);
      assert.ok(!/\b(this|dies\w*) PC\b/.test(description), `${lang}/${id}: ${description}`);
      seen.add(description);
    }
    assert.equal(seen.size, checkIds.length);
  }
});

test('a text for a check that could not run never leads its page, its description or its row in a list', () => {
  const unread = /^(We|Tunero) (could|can) ?not |^Windows does not (tell|report)|^(Wir konnten|Wir können|Tunero konnte|Windows verrät|Windows meldet) .*nicht/;
  for (const lang of ['en', 'de'] as const)
    for (const id of checkIds) {
      const page = explainPage(lang, id);
      assert.notEqual(page.status, 'Unknown', `${lang}/${id}: ${page.description}`);
      assert.ok(!unread.test(text(page.summary[0])), `${lang}/${id}: ${page.summary[0]}`);
      // Where it does stand, it is named for what it is.
      const unknown = lang === 'en' ? 'Could not be checked' : 'Nicht prüfbar';
      for (const other of page.outcomes) if (/^(We could not (read|check)|Wir konnten nicht (lesen|prüfen))/.test(text(other.html[0]))) assert.equal(other.status, unknown, `${lang}/${id}: ${other.html[0]}`);
    }
});

test('a result where all is well is not called a problem or worth a look', () => {
  for (const [id, text] of [['A.rebar', 'Resizable BAR is active'], ['F20.vrr', 'windowed games'], ['A.apo', 'its driver is probably installed'], ['A.pcieLink', 'nothing to do'], ['A.videoMemory', 'more than the 8 GB']] as const)
    assert.equal(explainPage('en', id).outcomes.find((x) => x.html[0].includes(text))?.status, 'OK', id);
});

test('throttling leads with the processor, not with a weak charger', () => {
  assert.match(explainPage('en', 'F23.throttling').summary[0], /^<p>The processor could not hold its full performance/);
  // Nor does the page about an old BIOS lead with one that is not old.
  assert.match(explainPage('en', 'A.biosAge').summary[0], /is more than a year old/);
});

test('the name of a value does not repeat the article or the possessive before it', () => {
  // The app writes "your ROG STRIX B650E-F"; the site wrote "your your mainboard" and "deinem dein Mainboard".
  const doubled = /(?:\b(?:the|an?|your)|\b(?:de[rmns]|die|das|dein\w*|eine?[rmns]?)) (?=<span class="gap">(?:the|an?|your|de[rmns]|die|das|dein\w*|eine?[rmns]?) )/i;
  for (const lang of ['en', 'de'] as const)
    for (const id of pageIds) {
      const page = explainPage(lang, id);
      for (const html of [...page.summary, ...page.sections.flatMap((x) => x.html), ...page.outcomes.flatMap((x) => [...x.html, ...x.details.flatMap((y) => y.html)])]) assert.ok(!doubled.test(html), `${lang}/${id}: ${html}`);
    }
});

test('the page the app keeps for a removed tweak is not on the site', () => {
  assert.ok(!pageIds.includes('retired'));
});

test('a preview says that it is one, and no row claims a check that did not happen', () => {
  for (const [lang, preview] of [['en', 'Preview'], ['de', 'Vorschau']] as const)
    for (const id of tweakIds) {
      const facts = explainPage(lang, id).facts;
      const tweak = allTweaks.find((x) => (x.docs ?? x.id) === id);
      if (tweak) assert.equal(facts.some((fact) => fact.label === preview), Boolean(tweak.preview), `${lang}/${id}`);
      assert.ok(!facts.some((fact) => /how it was checked|wie er geprüft wurde/.test(fact.value)), `${lang}/${id}`);
    }
});

test('every tweak page has a risk, also where the app builds the change on the PC', () => {
  for (const id of tweakIds) assert.ok(explainPage('en', id).facts.some((fact) => fact.label === 'Risk'), id);
  const fact = (id: string, label: string) => explainPage('en', id).facts.find((x) => x.label === label)?.value;
  for (const id of ['device.msiMode', 'device.interruptAffinity', 'fix.leftoverBoot']) {
    assert.equal(fact(id, 'Risk'), 'Risky', id);
    assert.ok(explainPage('en', id).undo.some((text) => text.includes('recovery environment')), id);
  }
  assert.equal(fact('device.msiMode', 'Takes effect'), 'after a restart');
  assert.ok(explainPage('en', 'device.msiMode').undo.some((text) => text.startsWith('A restart is needed')));
  assert.equal(fact('service.change', 'Risk'), 'Safe, sometimes Moderate, sometimes Risky');
  assert.equal(fact('startup.delete', 'Takes effect'), 'in some cases after signing out and in again');
  // Only what is true every time has the app's own sentence about the undo.
  assert.ok(!explainPage('en', 'startup.delete').undo.some((text) => text.startsWith('Sign out and in again')));
});

test('a fix has the rating of the check it fixes, never more than its own', () => {
  assert.equal(explainPage('en', 'fix.refreshRate').level, '5');
  assert.equal(explainPage('en', 'fix.refreshRate').level, explainPage('en', 'F1.refresh').level);
  assert.equal(explainPage('en', 'fix.nvidiaGlobal').level, explainPage('en', 'F7.nvidiaGlobal').level);
  assert.equal(explainPage('en', 'fix.gpuPreference').level, explainPage('en', 'F4.gpuPreference').level);
  // The frame limit is the lesser half of what that check finds.
  assert.equal(explainPage('en', 'fix.nvidiaFrameCap').level, '2');
  assert.equal(explainPage('en', 'fix.refreshRate').facts[0].value, 'up to 5 of 5');
});

const docsDir = 'src/Optimizer.Core/Catalog/Docs';

/** The lines of a page file, without marks for bold text, and without those the site leaves out: next to the Fix button. */
function pageLines(lang: 'en' | 'de', id: string): string[] {
  const blocks: string[] = [];
  return read(`${docsDir}/${lang}/${id}.md`).split(/\r?\n/).filter((line) => {
    const block = line.match(/^:::\s*(.*)$/);
    if (block && block[1] && !block[1].startsWith('include')) blocks.push(block[1].trim());
    else if (block && !block[1]) blocks.pop();
    return !block && !blocks.includes('if fix');
  }).map((line) => line.replaceAll('**', ''));
}

test('the page of a check with a Fix button also says how to do it by hand', () => {
  const heading = { en: 'How to fix', de: 'So behebst du es' };
  const some = { en: 'Only where it applies', de: 'Nur, wenn es zutrifft' };
  const fixable = checkIds.filter((id) => read(`${docsDir}/en/${id}.md`).includes('::: if fix'));
  assert.ok(fixable.length >= 10);
  for (const lang of ['en', 'de'] as const)
    for (const id of fixable) {
      const steps = explainPage(lang, id).sections.find((section) => section.heading === heading[lang])!.html.join('');
      const always = steps.split(/<\/(?:p|li)>/).filter((step) => !step.includes(some[lang]));
      assert.ok(always.some((step) => /<strong>|<code>|&gt;/.test(step)), `${lang}/${id}: ${text(always.join(''))}`);
    }
});

test('a check page points at nothing that only the app window has', () => {
  // The same text is in the app, under the list of what was found, and on the site, where there is no such list: it names the place.
  const window = {
    en: [/\b(list|facts?|names|entries|ids|values|settings|places|lines|page|Latest")\b[^.]{0,25}\babove\b/i, /\babove in the\b/, /\bstands behind it\b/, /\bthis app\b/i, /\bone click\b/i, /What we found/],
    de: [/(Liste|Fakten|Namen|Einträge|Kennungen|Werte|Orte|Zeilen|Neuestes“)[^.]{0,30}\boben\b/, /\boben (in (den|der)|„|dafür)/, /\bdiese[rn]? App\b/i, /\bEin Klick\b/i, /Was wir gefunden haben/],
  };
  // Commands and pages of the app, by the names they have there.
  const app = {
    en: /\bignore this result\b|\b(Overview|Startup|Storage|Cleanup|Changes|Performance|Games|Services|Tweaks|Tools) page\b/i,
    de: /Ergebnis ignorieren|ignoriere dieses Ergebnis|\bSeite (Übersicht|Autostart|Speicher|Bereinigung|Änderungen|Leistung|Spiele|Dienste|Tweaks|Tools)\b/i,
  };
  const wrong: string[] = [];
  for (const lang of ['en', 'de'] as const)
    for (const id of checkIds)
      for (const line of pageLines(lang, id)) if (window[lang].some((x) => x.test(line)) || (app[lang].test(line) && !line.includes('Tunero'))) wrong.push(`${lang}/${id}: ${line}`);
  assert.deepEqual(wrong, []);
});

test('the sources are the ones of the page file', () => {
  assert.ok(sourceLines('en', 'A.xmp').every((line) => line.startsWith('https://')));
  // An address that ends with a bracket keeps it.
  for (const id of pageIds) for (const source of explainPage('en', id).sources) for (const [, href] of source.matchAll(/href="([^"]+)"/g)) assert.equal(href.split('(').length, href.split(')').length, `${id}: ${href}`);
});
