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
export type CatalogTweak = {
  id: string;
  category: string;
  docs?: string;
  subject?: string;
  hidden?: boolean;
  undocumented?: boolean;
  preview?: boolean;
  restart?: boolean;
  signOut?: boolean;
  bootCritical?: boolean;
  scope?: string;
  reversibility?: string;
  conflictsWith?: string[];
  risk: string;
  impact: { gaming: number; basis: string };
  impactOverrides?: Override[];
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
  let summary = sections[0];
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
 * The titles of the scan's checks: the explanation pages A.*, F*.* and G.* (a placeholder such as {{min}} is dropped),
 * alphabetical. Fails the build when their number no longer matches the README's count.
 */
export function checkTitles(lang: Lang): string[] {
  const titles = readdirSync(join(root, `src/Optimizer.Core/Catalog/Docs/${lang}`))
    .filter((f) => f.endsWith('.md') && isCheck(f.slice(0, -3)))
    .map((f) => docTitle(lang, f.slice(0, -3))!.replace(/\s*\{\{\w+\}\}/g, ''))
    .sort((a, b) => a.localeCompare(b, lang));
  if (titles.length !== counts.checks) throw new Error(`${titles.length} check pages, but the README says ${counts.checks} checks`);
  return titles;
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
 * A tweak's rating for games on a PC where `fact` is true, as its `impactOverrides` set it, with the app's sentence on
 * why it is higher there. Fails the build when the catalog has no such override.
 */
export function tweakImpactWhen(id: string, fact: string, lang: Lang): { impact: number; reason: string } {
  const override = catalog.find((x) => x.id === id)?.impactOverrides?.find((o) => o.when?.fact === fact && o.when.eq === true);
  if (override?.gaming === undefined) throw new Error(`Tweak ${id} has no rating for ${fact}`);
  return { impact: override.gaming, reason: labels(lang)[override.reasonKey] ?? '' };
}

/** A catalog tweak's rating for games on most PCs, the basis of that rating, its risk and what it does. */
export function tweak(id: string): { impact: number; basis: string; risk: string; actions: TweakAction[]; fixes: string[] } {
  const t = catalog.find((x) => x.id === id);
  if (!t) throw new Error(`Tweak ${id} not found in the catalog`);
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

/** The label of a tweak's category, as the app shows it (Catalog/Data/labels.json). */
export function tweakCategory(id: string, lang: Lang): string {
  const t = catalog.find((x) => x.id === id);
  const label = t?.category && labels(lang)[`category.${t.category}`];
  if (!label) throw new Error(`Tweak ${id} has no category label`);
  return label;
}
