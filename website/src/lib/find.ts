// The search of the explanation pages: plain functions over one small list per language (pages/explanations.json.ts),
// used by the script on the list pages and by the tests. No page of the site needs it to be read.
export type Kind = 'tweak' | 'check' | 'leftOut';

/** One page in the list. Short names, because the browser loads all of them at once. */
export interface FindEntry {
  /** Kind. */
  k: Kind;
  /** Id, which is also the last part of the address. */
  i: string;
  /** Title. */
  t: string;
  /** What the page is about, in one or two sentences. */
  s: string;
  /** What a check reports: searched like `s`, not shown. */
  r?: string;
  /** Other words people look for: the title in the other language, the app's search words, registry keys and values. */
  w: string;
}

const folders: Record<Kind, string> = { tweak: 'tweaks', check: 'checks', leftOut: 'left-out' };
export const entryPath = (entry: Pick<FindEntry, 'k' | 'i'>, prefix: string) => `${prefix}/${folders[entry.k]}/${entry.i}/`;

/** Lower case, without accents and umlauts, so "grösse", "größe" and "grosse" are the same word. */
export const fold = (text: string) =>
  text
    .toLowerCase()
    .replace(/ß/g, 'ss')
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '');

const split = (text: string) => fold(text).split(/[^a-z0-9]+/).filter(Boolean);

/** How well a word fits a text: the whole word, the start of one, or a part of one (German compounds). */
function fit(word: string, text: string, words: string[]): number {
  if (words.includes(word)) return 4;
  if (words.some((x) => x.startsWith(word))) return 3;
  return word.length >= 4 && text.includes(word) ? 2 : 0;
}

type Prepared = { entry: FindEntry; title: string[]; summary: string[]; words: string[]; titleText: string; summaryText: string; wordsText: string };
const prepared = new WeakMap<FindEntry[], Prepared[]>();
function prepare(entries: FindEntry[]): Prepared[] {
  let list = prepared.get(entries);
  if (!list) {
    list = entries.map((entry) => ({
      entry,
      title: split(entry.t),
      summary: split(`${entry.s} ${entry.r ?? ''}`),
      words: split(`${entry.i} ${entry.w}`),
      titleText: split(entry.t).join(''),
      summaryText: fold(`${entry.s} ${entry.r ?? ''}`),
      // Joined, so "HwSchMode", "hw sch mode" and a pasted registry path all find the value.
      wordsText: split(`${entry.i} ${entry.w}`).join(''),
    }));
    prepared.set(entries, list);
  }
  return list;
}

/** Words that say nothing about what is meant. */
const fillers = new Set('the a an is my to in on of and or how do i der die das ein eine ist mein meine zu im auf und oder wie ich'.split(' '));

/** The pages every word of the query fits, best first: the title counts most, then the search words, then the summary. */
export function find(entries: FindEntry[], query: string): FindEntry[] {
  const all = split(
    query
      // The start of a pasted registry path is the same for hundreds of values. A .reg file has it in brackets, with a
      // minus for a key it deletes.
      .replace(/^\s*(?:\[-?)?(?:computer\\)?(?:HKLM|HKCU|HKU|HKEY_[A-Z_]+):?\\/i, '')
      // Of a value there ("HwSchMode"=dword:00000002), the name.
      .replace(/^\s*"([^"]+)"\s*=.*$/, '$1'),
  );
  const wanted = all.some((word) => !fillers.has(word)) ? all.filter((word) => !fillers.has(word)) : all;
  if (wanted.length === 0) return [];
  const phrase = wanted.join('');
  const hits: { entry: FindEntry; score: number }[] = [];
  for (const x of prepare(entries)) {
    let score = 0;
    let missing = false;
    for (const word of wanted) {
      const best = Math.max(fit(word, x.titleText, x.title) * 10, fit(word, x.wordsText, x.words) * 6, fit(word, x.summaryText, x.summary) * 3);
      if (best === 0) {
        missing = true;
        break;
      }
      score += best;
    }
    if (missing) {
      // A registry path or a value name written in one piece or in several.
      if (phrase.length < 6 || !x.wordsText.includes(phrase)) continue;
      score = 20;
    }
    if (x.titleText.startsWith(phrase)) score += 25;
    else if (phrase.length >= 4 && (x.titleText.includes(phrase) || x.wordsText.includes(phrase))) score += 10;
    hits.push({ entry: x.entry, score });
  }
  return hits.sort((a, b) => b.score - a.score || a.entry.t.length - b.entry.t.length || a.entry.t.localeCompare(b.entry.t)).map((hit) => hit.entry);
}
