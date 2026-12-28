// Facts read from the repository at build time, so the site never repeats a number or a text by hand.
// The build and the tests run in website/, so the repository root is one folder up.
import { readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import { localPath, type Lang } from '../i18n/index.ts';

const root = join(process.cwd(), '..');
const texts = new Map<string, string>();
const parsed = new Map<string, any>();
/** A text file of the repository, by its path from the root; read once per build. */
export function read(path: string): string {
  let text = texts.get(path);
  if (text === undefined) texts.set(path, (text = readFileSync(join(root, path), 'utf8').replace(/\r\n/g, '\n')));
  return text;
}
/** A JSON file of the repository. Some of the app's data files have comment lines, as its own reader allows. */
export function readJson(path: string) {
  let data = parsed.get(path);
  if (data === undefined) parsed.set(path, (data = JSON.parse(read(path).replace(/^\s*\/\/.*$/gm, ''))));
  return data;
}

/** The repository on GitHub. The old PCOptimizer address redirects here. */
export const repo = 'https://github.com/jozuern/Tunero';
/** Where people can support the project, as in .github/FUNDING.yml. */
export const support = { kofi: 'https://ko-fi.com/jozuern', sponsors: 'https://github.com/sponsors/jozuern' };
export const download = `${repo}/releases/latest/download/Tunero.exe`;
/** An explanation page of the app (Catalog/Docs/{lang}/{id}.md) on this site: a check under /checks/, all others under /tweaks/. */
export const docPage = (lang: Lang, id: string) => localPath(lang, `/${isCheck(id) ? 'checks' : 'tweaks'}/${id}/`);
/** The file behind that page, on GitHub: where a mistake in it can be fixed. */
export const docSource = (lang: Lang, id: string) => `${repo}/blob/main/src/Optimizer.Core/Catalog/Docs/${lang}/${id}.md`;
/** The ids of the scan's checks: A.* and F*.*, G.* (game access) and P.* (protection). */
export const isCheck = (id: string) => /^[AFGP]\d*\.[^.]+$/.test(id);

/**
 * Package managers that offer Tunero, each set to true once its package is live (winget since 2026-12-14, when its
 * first version passed review). The site shows only these.
 */
export const packages = {
  winget: { live: true, commands: ['winget install jozuern.Tunero'] },
  choco: { live: true, commands: ['choco install tunero'] },
  scoop: { live: true, commands: ['scoop bucket add tunero https://github.com/jozuern/scoop-bucket', 'scoop install tunero/tunero'] },
};

/** Operator details for the legal notice (Impressum, § 5 DDG and § 18 MStV). */
export const operator = {
  name: 'Joshua Zürn',
  street: 'Jagststraße 49',
  city: '74861 Neudenau',
  country: { en: 'Germany', de: 'Deutschland' },
  email: 'contact@tunero.dev',
};

// The README's counts are checked against the catalog by DocsConsistencyTests, so they are safe to reuse.
const readme = read('README.md');
const count = (pattern: RegExp) => {
  const m = readme.match(pattern);
  if (!m) throw new Error(`README no longer contains ${pattern}`);
  return Number(m[1]);
};

type Action = {
  type: string;
  hive?: string;
  path?: string;
  name?: string;
  value?: unknown;
  kind?: string;
  missingMeans?: unknown;
  windowsDefault?: { value?: unknown; delete?: boolean };
  setting?: string;
  ac?: number;
  dc?: number;
  /** What the other action types write (lib/changes.ts reads them). */
  [key: string]: unknown;
};
type Override = { when?: { fact: string; eq: unknown }; gaming?: number; reasonKey: string };
/** A condition of the catalog on what the scan read about a PC. */
export type Condition = { fact: string; eq?: unknown; in?: unknown[]; gte?: number } | { not: Condition } | { all: Condition[] };
/** What the scan read, by the catalog's fact names. */
export type Facts = Record<string, string | number | boolean>;
export type CatalogTweak = {
  id: string;
  category: string;
  docs?: string;
  subject?: string;
  hidden?: boolean;
  undocumented?: boolean;
  preview?: boolean;
  /** A preview that was applied and undone in a test VM: the file with that result. */
  tried?: string;
  restart?: boolean;
  signOut?: boolean;
  bootCritical?: boolean;
  scope?: string;
  reversibility?: string;
  conflictsWith?: string[];
  risk: string;
  impact: { gaming: number; basis: string };
  impactOverrides?: Override[];
  /** Which PCs it is for, and on which of them the Overview recommends it. */
  appliesTo?: { formFactor?: string; minBuild?: number; when?: Condition };
  recommendWhen?: Condition;
  fixes?: string[];
  actions: Action[];
};

const tweaksDir = 'src/Optimizer.Core/Catalog/Tweaks';
/** Every tweak of the catalog, also the few the Tweaks page does not list (hidden). */
export const allTweaks: CatalogTweak[] = readdirSync(join(root, tweaksDir))
  .filter((f) => f.endsWith('.json'))
  .sort()
  .flatMap((f) => JSON.parse(read(`${tweaksDir}/${f}`)).tweaks as CatalogTweak[]);
const catalog = allTweaks.filter((t) => !t.hidden);

export const counts = {
  checks: count(/(\d+) read-only checks/),
  tweaks: catalog.length,
  apps: count(/(\d+) removable apps/),
};

export type CheckStatus = 'Ok' | 'Info' | 'Problem' | 'Unknown' | 'Unsupported';

export interface Doc {
  title: string;
  summary: string;
  sources: string[];
}

/**
 * An explanation page of the app (Catalog/Docs/{lang}/{id}.md): its title, the summary (the first section; on a check
 * page the block for `status`) with `{{name}}` placeholders filled from `vars` and citation marks removed, and sources.
 */
export function doc(id: string, lang: Lang, options: { status?: CheckStatus; vars?: Record<string, string> } = {}): Doc {
  const text = read(`src/Optimizer.Core/Catalog/Docs/${lang}/${id}.md`);
  const title = text.match(/^# (.+)$/m)![1].trim();
  const sections = text.split(/^## /m).slice(1).map((p) => p.slice(p.indexOf('\n') + 1).trim());
  // Where a page has a text for each goal, the one for games counts, as on its explanation page here (page-text.ts).
  let summary = sections[0].replace(/^::: goal ([\w,]+)\n([\s\S]*?)\n:::$/gm, (_, goals: string, body: string) => (goals.split(',').includes('gaming') ? body : ''));
  const blocks = [...summary.matchAll(/^::: status ([\w,]+)\n([\s\S]*?)\n:::/gm)];
  if (blocks.length > 0) {
    const block = blocks.find((b) => b[1].split(',').includes(options.status ?? 'Problem'));
    if (!block) throw new Error(`${id} has no summary for status ${options.status}`);
    summary = block[2];
  }
  summary = summary
    .replace(/\{\{(\w+)\}\}/g, (_, name: string) => {
      const value = options.vars?.[name];
      if (value === undefined) throw new Error(`${id}: no value for {{${name}}}`);
      return value;
    })
    .replace(/\s*\[\d+\]/g, '')
    .trim();
  const sources = sections.at(-1)!.split('\n').map((l) => l.replace(/^\d+\.\s*/, '').trim()).filter(Boolean);
  return { title, summary, sources };
}

/** The app's own labels (Catalog/Data/labels.json): categories, states, what a change writes to. */
export const labels = (lang: Lang) => readJson('src/Optimizer.Core/Catalog/Data/labels.json')[lang] as Record<string, string>;

const docTitle = (lang: Lang, id: string) => {
  try {
    return read(`src/Optimizer.Core/Catalog/Docs/${lang}/${id}.md`).match(/^# (.+)$/m)![1].trim();
  } catch {
    return undefined;
  }
};

/**
 * A tweak, a check or a change in the app's everyday words (Catalog/Data/plain.json): what the simple view calls it and
 * what people will notice.
 */
export function plainText(id: string, lang: Lang): { title: string; notice: string } {
  const entry = readJson('src/Optimizer.Core/Catalog/Data/plain.json')[id] as { title: Record<Lang, string>; notice: Record<Lang, string> } | undefined;
  if (!entry) throw new Error(`plain.json has no words for ${id}`);
  return { title: entry.title[lang], notice: entry.notice[lang] };
}

export interface TweakSet {
  id: string;
  title: string;
  text: string;
  /** The settings its one button applies, and the ones people decide about one by one. */
  tweaks: string[];
  more: string[];
}

/** The sets of the simple view of Windows tweaks (Catalog/Data/tweak-sets.json), in the file's order. */
export const tweakSets = (lang: Lang): TweakSet[] =>
  (readJson('src/Optimizer.Core/Catalog/Data/tweak-sets.json').sets as { id: string; title: Record<Lang, string>; text: Record<Lang, string>; tweaks: string[]; more: string[] }[]).map((set) => ({
    id: set.id,
    title: set.title[lang],
    text: set.text[lang],
    tweaks: set.tweaks,
    more: set.more,
  }));

/** Whether a condition of the catalog holds on a PC with these facts. A fact nobody gave stops the build. */
export function holds(condition: Condition, facts: Facts): boolean {
  if ('not' in condition) return !holds(condition.not, facts);
  if ('all' in condition) return condition.all.every((c) => holds(c, facts));
  const value = facts[condition.fact];
  if (value === undefined) throw new Error(`The demo PC does not say what ${condition.fact} is`);
  if (condition.in) return condition.in.includes(value);
  if (condition.gte !== undefined) return Number(value) >= condition.gte;
  if ('eq' in condition) return value === condition.eq;
  throw new Error(`A condition on ${condition.fact} of a kind the site does not know`);
}

/** The parts of Windows that look different after a tweak (LookChange.cs), by the last part of the app's Sheet_Look keys. */
export function lookAreas(id: string): string[] | undefined {
  const line = read('src/Optimizer.Core/Tweaks/LookChange.cs').match(new RegExp(`\\["${id.replace(/[\\^$.*+?()[\]{}|]/g, '\\$&')}"\\] = \\[([^\\]]+)\\]`));
  return line?.[1].split(',').map((area) => area.trim().replace('LookArea.', ''));
}

export interface Symptom {
  title: string;
  examples: string;
  sentence: string;
  /** The checks and tweaks among its steps, in the app's order, each with its explanation page. */
  steps: { id: string; title: string; page: string }[];
}

interface SymptomEntry {
  id: string;
  title: Record<Lang, string>;
  examples: Record<Lang, string>;
  sentence: Record<Lang, string>;
  steps: { kind: string; id: string }[];
}
const symptomEntries = () => readJson('src/Optimizer.Core/Catalog/Data/symptoms.json').symptoms as SymptomEntry[];

/** How many symptoms Fix a problem lists. */
export const symptomCount = () => symptomEntries().length;

/** What Fix a problem says about a symptom (Catalog/Data/symptoms.json). */
export function symptom(id: string, lang: Lang): Symptom {
  const entry = symptomEntries().find((s) => s.id === id);
  if (!entry) throw new Error(`symptoms.json has no ${id}`);
  const steps = entry.steps
    .filter((step) => step.kind === 'check' || step.kind === 'tweak')
    .map((step) => {
      const title = docTitle(lang, step.id);
      if (!title) throw new Error(`${id}: ${step.id} has no ${lang} page`);
      return { id: step.id, title: title.replace(/\s*\{\{\w+\}\}/g, ''), page: docPage(lang, step.id) };
    });
  return { title: entry.title[lang], examples: entry.examples[lang], sentence: entry.sentence[lang], steps };
}

/** What a fix by hand asks of people ("In the BIOS, about 10 minutes, free."), from Catalog/Data/findings.json. */
export function effort(id: string, lang: Lang): string {
  const entry = (readJson('src/Optimizer.Core/Catalog/Data/findings.json').entries as { id: string; who: string; time: string; cost: string; variant?: string; when?: string }[]).find((e) => e.id === id && !e.variant && !e.when);
  if (!entry) throw new Error(`findings.json has no entry for ${id}`);
  const words = labels(lang);
  return `${(['who', 'time', 'cost'] as const)
    .map((part) => {
      const key = `guide.${part}.${entry[part][0].toUpperCase()}${entry[part].slice(1)}`;
      if (!words[key]) throw new Error(`labels.json has no ${key} (${lang})`);
      return words[key];
    })
    .join(', ')}.`;
}

/** How many checks the scan has: their explanation pages (A.*, F*.* and G.*). Fails the build when the README says another number. */
export function checkCount(lang: Lang): number {
  const pages = readdirSync(join(root, `src/Optimizer.Core/Catalog/Docs/${lang}`)).filter((f) => f.endsWith('.md') && isCheck(f.slice(0, -3))).length;
  if (pages !== counts.checks) throw new Error(`${pages} check pages, but the README says ${counts.checks} checks`);
  return pages;
}

/** The source of every check class, by check id (from `const string Id` to the next one). */
const checkSources = (() => {
  const dir = join(root, 'src/Optimizer.Core/Findings');
  const sources = new Map<string, string>();
  for (const file of readdirSync(dir, { recursive: true }) as string[]) {
    if (!file.endsWith('.cs')) continue;
    for (const part of readFileSync(join(dir, file), 'utf8').split('const string Id = "').slice(1))
      sources.set(part.slice(0, part.indexOf('"')), part);
  }
  return sources;
})();

/**
 * Every rating for games a check can give: the literal values of its `Impact = ...`, a plain number or each branch of
 * a conditional. Checks set their rating in code, so this is how the site knows a rating it shows is a real one.
 */
export function checkImpacts(id: string): number[] {
  const source = checkSources.get(id);
  if (!source) throw new Error(`Check ${id} not found in Findings`);
  const expressions = [...source.matchAll(/Impact = ([^,;\n]+)/g)].map((m) => m[1]);
  // A rating computed by a method of the class (A.xmp: Impact = Impact(p.Cpu, c)) counts with every value it returns.
  if (/Impact = Impact\(/.test(source)) {
    const method = source.match(/static int Impact\([^)]*\)\s*\{([\s\S]*?)\n    \}/);
    if (!method) throw new Error(`Check ${id} computes its rating in a method the site cannot read`);
    expressions.push(...[...method[1].matchAll(/return ([^;]+);/g)].map((m) => m[1]));
  }
  const values = expressions
    .flatMap((expression) => expression.split(/[?:]/))
    .map((x) => x.trim())
    .filter((x) => /^\d$/.test(x))
    .map(Number);
  return [...new Set(values)].sort();
}

/** An integer constant of a check class (`const int Name = 8;`), such as the count F16.startupPrograms reports from. */
export function checkConstant(id: string, name: string): number {
  const source = checkSources.get(id);
  if (!source) throw new Error(`Check ${id} not found in Findings`);
  const m = source.match(new RegExp(`const int ${name} = (\\d+);`));
  if (!m) throw new Error(`Check ${id} has no const int ${name}`);
  return Number(m[1]);
}

export type TweakAction = Action;

/** The findings a catalog tweak fixes (its `fixes` list). */
export const tweakFixes = (id: string) => tweak(id).fixes;

/**
 * A tweak's rating for games on a PC with these facts, as its `impactOverrides` set it, with the app's sentence on why it
 * is higher there; undefined where the rating for most PCs counts.
 */
export function tweakImpactOn(id: string, facts: Facts, lang: Lang): { impact: number; reason: string } | undefined {
  const override = catalogTweak(id).impactOverrides?.find((o) => o.when && holds(o.when, facts));
  return override?.gaming === undefined ? undefined : { impact: override.gaming, reason: labels(lang)[override.reasonKey] ?? '' };
}

/** A tweak of the catalog as it stands there. */
export function catalogTweak(id: string): CatalogTweak {
  const t = catalog.find((x) => x.id === id);
  if (!t) throw new Error(`Tweak ${id} not found in the catalog`);
  return t;
}

/** A catalog tweak's rating for games on most PCs, the basis of that rating, its risk and what it does. */
export function tweak(id: string): { impact: number; basis: string; risk: string; actions: TweakAction[]; fixes: string[] } {
  const t = catalogTweak(id);
  return { impact: t.impact.gaming, basis: t.impact.basis, risk: t.risk, actions: t.actions, fixes: t.fixes ?? [] };
}

/**
 * A tweak's gaming impact (0 to 5) on most PCs, and the highest rating a condition on some PCs gives it, with the
 * labels.json key of the app's reason. The app's sentence speaks of the PC it runs on, so the site words its own.
 */
export interface TweakImpact {
  id: string;
  /** The id of its explanation page. */
  docs: string;
  title: string;
  impact: number;
  basis: string;
  higher?: { impact: number; reasonKey: string };
}

/** The gaming impact of every tweak the app shows, in catalog order. */
export function tweakImpacts(lang: Lang): TweakImpact[] {
  return catalog.map((t) => {
    const title = docTitle(lang, t.docs ?? t.id) ?? t.id;
    const top = (t.impactOverrides ?? [])
      .filter((o) => (o.gaming ?? 0) > t.impact.gaming)
      .sort((a, b) => b.gaming! - a.gaming!)[0];
    return {
      id: t.id,
      docs: t.docs ?? t.id,
      title: t.subject ? `${title}: ${t.subject}` : title,
      impact: t.impact.gaming,
      basis: t.impact.basis,
      higher: top && { impact: top.gaming!, reasonKey: top.reasonKey },
    };
  });
}

/** The title of a tweak's explanation page. */
export const tweakTitle = (id: string, lang: Lang) => {
  const t = catalog.find((x) => x.id === id);
  const title = t && docTitle(lang, t.docs ?? t.id);
  if (!title) throw new Error(`Tweak ${id} has no ${lang} page`);
  return t.subject ? `${title}: ${t.subject}` : title;
};

/** The display title of a removable inbox app (Catalog/Data/appx.json). */
export function inboxApp(name: string, lang: Lang): string {
  const apps = JSON.parse(read('src/Optimizer.Core/Catalog/Data/appx.json')).apps as { name: string; title: string; titleDe?: string }[];
  const app = apps.find((a) => a.name === name);
  if (!app) throw new Error(`Inbox app ${name} not found in appx.json`);
  return lang === 'de' ? (app.titleDe ?? app.title) : app.title;
}

/** How a removed inbox app comes back (appx.json): store = from the Microsoft Store, none = not offered there. */
export function inboxAppReinstall(name: string): string {
  const apps = JSON.parse(read('src/Optimizer.Core/Catalog/Data/appx.json')).apps as { name: string; reinstall: string }[];
  const app = apps.find((a) => a.name === name);
  if (!app) throw new Error(`Inbox app ${name} not found in appx.json`);
  return app.reinstall;
}

/** The newest `versions` released sections of CHANGELOG.md (English only), as written there; Unreleased is left out. */
export function changelog(versions: number): { version: string; body: string }[] {
  return read('CHANGELOG.md')
    .split(/^## /m)
    .slice(1)
    .filter((part) => /^\d+\.\d+\.\d+\s/.test(part))
    .slice(0, versions)
    .map((part) => ({ version: part.slice(0, part.indexOf('\n')).trim(), body: part.slice(part.indexOf('\n') + 1).trim() }));
}

const resx = (lang: Lang) => {
  const text = read(`src/Optimizer.App/Resources/Strings${lang === 'de' ? '.de' : ''}.resx`);
  const entities: Record<string, string> = { amp: '&', lt: '<', gt: '>', quot: '"', apos: "'" };
  return new Map(
    [...text.matchAll(/<data name="([^"]+)"[^>]*>\s*<value>([\s\S]*?)<\/value>/g)].map((m) => [m[1], m[2].replace(/&(\w+);/g, (_, name: string) => entities[name] ?? `&${name};`)]),
  );
};
const appStrings = { en: resx('en'), de: resx('de') };

/** A text of the app itself (Optimizer.App/Resources/Strings*.resx), so the demo app says what the real one says. */
export function appString(key: string, lang: Lang): string {
  const value = appStrings[lang].get(key);
  if (value === undefined) throw new Error(`Strings.resx has no ${key}`);
  return value;
}

/** The sections of the app's list of tweaks with their categories, in its order (TweakSections.cs). */
export const tweakSections: { key: string; categories: string[] }[] = [...read('src/Optimizer.Core/Tweaks/TweakSections.cs').matchAll(/\("(\w+)", \[([^\]]+)\]\)/g)].map(([, key, categories]) => ({
  key,
  categories: [...categories.matchAll(/"(\w+)"/g)].map((m) => m[1]),
}));

/** The section a tweak stands in when nothing else puts it in a group of its own. */
export function tweakSection(id: string): string {
  const t = catalog.find((x) => x.id === id);
  const section = tweakSections.find((s) => t?.category && s.categories.includes(t.category));
  if (!section) throw new Error(`Tweak ${id} is in no section`);
  return section.key;
}
