// The app's explanation pages (Optimizer.Core/Catalog/Docs) as pages of the site: every check under /checks/{id}/ and
// every tweak and repair under /tweaks/{id}/, in both languages, with what the catalog knows about them.
import { readdirSync } from 'node:fs';
import { join } from 'node:path';
import { t, type Lang } from '../i18n/index.ts';
import { checkAbout } from '../i18n/check-about.ts';
import { explainCopy } from '../i18n/explain.ts';
import { ratingBoard, type BoardEntry, type UnratedCheck } from './board.ts';
import { changes, registryKeys, undoTexts, type Change } from './changes.ts';
import { blocks, inline, linesFor, outcomes, parsePage, plain, type Case, type PageText } from './page-text.ts';
import { allTweaks, docPage, docSource, isCheck, labels, read, readJson, type CatalogTweak } from './repo.ts';

export interface Fact {
  label: string;
  value: string;
  /** Smaller words after the value: how sure a rating is, whose estimate a time is. */
  note?: string;
}

export interface ExplainSection {
  id: string;
  heading: string;
  html: string[];
}

export interface OtherOutcome {
  status: string;
  title?: string;
  html: string[];
  /** What the page says for this result and not for the main one. */
  details: ExplainSection[];
}

export interface PageLink {
  href: string;
  title: string;
}

export interface ExplainPage {
  id: string;
  kind: 'tweak' | 'check';
  title: string;
  path: string;
  /** The result a check's page leads with. */
  status: string;
  /**
   * What the page is about, as plain text: for search engines, the lists and the search. A tweak's summary; for a check a
   * text of its own (i18n/check-about.ts), because its summary is a result.
   */
  description: string;
  summary: string[];
  theme: string;
  themeName: string;
  /** The rating in the lists: "3", or "up to 3" where only some PCs get it. None at 0 and for checks without a rating. */
  level?: string;
  facts: Fact[];
  /** Per tweak that shares the page (the DNS servers), what it writes. Empty for a check; `undefined` where it depends on a choice. */
  changes?: { subject?: string; items: Change[] }[];
  /** Without a list of changes: what the scan finds decides what is written, not a choice in the app. */
  dependsOnScan: boolean;
  /** Notes under the list of changes. */
  userScope?: string;
  undo: string[];
  sections: ExplainSection[];
  outcomes: OtherOutcome[];
  sources: string[];
  related: PageLink[];
  /** It has gaps for values of the PC. */
  gaps: boolean;
  edit: string;
}

export interface Theme {
  id: string;
  name: string;
  pages: ExplainPage[];
}

const docsDir = 'src/Optimizer.Core/Catalog/Docs';
/**
 * The ids of all explanation pages. Not shared.*.md, which is text that pages include, and not "retired": the app shows it
 * for a change of an earlier version whose tweak is gone, and a visitor of the site has no such change in front of them.
 */
export const pageIds = readdirSync(join(process.cwd(), '..', docsDir, 'en'))
  .filter((file) => file.endsWith('.md') && !file.startsWith('shared.'))
  .map((file) => file.slice(0, -3))
  .filter((id) => id !== 'retired');

/** The themes of the checks, in the order of the list. explain.test.ts fails for a check without one. */
const checkThemes: Record<string, string[]> = {
  display: ['F1.refresh', 'F2.edidRefresh', 'F3.monitorOnIgpu', 'F20.vrr', 'F27.laptopPanel'],
  graphics: ['A.amdAdrenalin', 'A.igpuUnused', 'A.pcieLink', 'A.rebar', 'A.videoMemory', 'F4.gpuPreference', 'F5.basicDisplay', 'F7.nvidiaGlobal', 'F14.overlays', 'F15.gpuDriverAge', 'F32.dlssModel'],
  processor: ['A.apo', 'F6.turbo', 'F8.powerMode', 'F9.powerSaver', 'F10.x3d', 'F15.amdChipset', 'F23.throttling'],
  memory: ['A.dualChannel', 'A.mixedRam', 'A.ryzenMemory', 'A.usableMemory', 'A.xmp', 'F13.lowRam'],
  drives: ['A.ssdFirmware', 'A.storageErrors', 'A.systemHdd', 'A.usbSpeed', 'F12.gamesOnHdd', 'F17.lowDiskSpace', 'F18.trim', 'F26.nvmeLink', 'F28.diskHealth'],
  laptop: ['F19.energySaver', 'F29.onBattery', 'F30.batteryWear'],
  network: ['F24.ethernetSpeed', 'F25.wifiBand'],
  stability: ['A.amdFtpm', 'A.arrowlake', 'A.biosAge', 'A.gpuResets', 'A.hardwareErrors', 'A.knownFaults', 'A.problemDevices', 'A.raptorlake', 'A.unexpectedRestarts'],
  windows: ['A.driverPolicy', 'A.restartPending', 'F11.backgroundCpu', 'F16.startupPrograms', 'F31.memoryIntegrity', 'A.virtualization'],
  protection: ['G.access', 'F21.leftovers', 'F22.secureBootCerts', 'P.autostart', 'P.exclusions', 'P.protection', 'P.remoteTools', 'P.rescue', 'P.updates'],
};
export const checkTheme = (id: string) => Object.keys(checkThemes).find((theme) => checkThemes[theme].includes(id)) ?? 'other';

/** The category of the pages whose changes the app builds on the PC, by the start of their id. */
const builtThemes: [start: string, category: string][] = [
  ['startup.', 'Startup'],
  ['service.', 'Services'],
  ['feature.', 'Features'],
  ['capability.', 'Features'],
  ['priority.', 'Priorities'],
  ['fix.', 'Fixes'],
  ['device.', 'Expert'],
  ['nvidia.', 'Graphics'],
];
/** The order of the tweak themes: what games and speed are about first, then the rest of Windows. */
const tweakOrder = [
  ...['Power', 'Graphics', 'Input', 'Memory', 'Storage', 'Network', 'Visual', 'Expert', 'Fixes', 'Battery', 'Quiet', 'Privacy', 'AI', 'Permissions', 'Security', 'Browser', 'Updates'],
  ...['Background', 'Startup', 'Services', 'Features', 'Priorities', 'Explorer', 'Personalize', 'Focus', 'Productivity', 'System', 'Leftovers'],
];

const tweaksOf = (docs: string) => allTweaks.filter((tweak) => (tweak.docs ?? tweak.id) === docs);

function tweakTheme(id: string): string {
  const theme = tweaksOf(id)[0]?.category ?? builtThemes.find(([start]) => id.startsWith(start))?.[1] ?? 'System';
  if (!tweakOrder.includes(theme)) throw new Error(`The category ${theme} of ${id} has no place in the list of tweaks (lib/explain.ts)`);
  return theme;
}

const texts = new Map<string, PageText>();
function pageText(lang: Lang, id: string): PageText {
  const key = `${lang}/${id}`;
  if (!texts.has(key)) texts.set(key, parsePage(read(`${docsDir}/${lang}/${id}.md`), lang));
  return texts.get(key)!;
}

type Rating = { entry?: BoardEntry; level?: number; unrated?: UnratedCheck['why'] };
const ratings = new Map<Lang, Map<string, Rating>>();
/** What the rating board says about a tweak or a check, so both always show the same number. */
function ratingOf(lang: Lang, id: string): Rating {
  if (!ratings.has(lang)) {
    const board = ratingBoard(lang);
    const all = new Map<string, Rating>();
    for (const row of board.rows) for (const entry of [...row.checks, ...row.tweaks]) all.set(entry.id, { entry, level: row.level });
    for (const check of board.unrated) all.set(check.id, { unrated: check.why });
    ratings.set(lang, all);
  }
  return ratings.get(lang)!.get(id) ?? {};
}

/** A section's address on its page. The headings are the same on every page of a kind, so the English one names it. */
const sectionIds: Record<string, string> = {
  'How it works': 'how',
  'Why it can help': 'why',
  Evidence: 'evidence',
  'Trade-offs & risks': 'risks',
  'When not to use it': 'when-not',
  'Why it matters': 'why',
  'How we detected it': 'detected',
  'How to fix': 'fix',
  'How to check the fix': 'check',
};
/** The order the app shows them in (Docs/DocStore.cs). */
const order = ['risks', 'when-not', 'fix', 'check', 'why', 'evidence', 'how', 'detected'];

/** A page's sections in the app's order, with the address of each; both languages have the same sections in the same order (DocLint). */
function sectionsOf(lang: Lang, id: string) {
  const english = pageText('en', id).sections;
  return pageText(lang, id)
    .sections.slice(1)
    .map((section, i) => ({ ...section, id: sectionIds[english[i + 1].heading], english: english[i + 1].heading }))
    .filter((section) => section.english !== 'Sources')
    .map((section) => {
      if (!section.id) throw new Error(`${id} has a section the site does not know: ${section.english}`);
      return section;
    })
    .sort((a, b) => order.indexOf(a.id) - order.indexOf(b.id));
}

/** The lines of the Sources section, without their numbers. */
export function sourceLines(lang: Lang, id: string): string[] {
  const section = pageText(lang, id).sections.at(-1)!;
  return linesFor(section.nodes, pageText(lang, id), { status: '', variant: 'default' })
    .filter((line) => line.trim())
    .map((line) => {
      const m = line.match(/^\d+\.\s+(.+)$/);
      if (!m) throw new Error(`${id}: a line under Sources without a number: ${line.slice(0, 60)}`);
      return m[1];
    });
}

const guides = () => readJson('src/Optimizer.Core/Catalog/Data/findings.json') as { entries: Guide[]; noSteps: string[] };
/** The variant a check's page leads with, where its first text is a special case (a weak charger is one of laptops) or not what the title is about. */
const leading: Record<string, string> = { 'A.biosAge': 'old', 'F23.throttling': 'cpu' };
const outcomesOf = (id: string, page: PageText) => outcomes(page, (result) => guides().noSteps.includes(`${id}:${result.variant}`), leading[id]);

type Guide = { id: string; variant?: string; when?: string; who: string; time: string; cost: string; risk: string };
/** What the fix of a check's main result asks of the reader, as the app's result shows it (Catalog/Data/findings.json). */
function effort(lang: Lang, id: string, result: Case, hasFix: boolean): Fact[] {
  const file = guides();
  if (result.status === 'Ok' || file.noSteps.includes(`${id}:${result.variant}`)) return [];
  const own = file.entries.filter((entry) => entry.id === id && !entry.when);
  const guide = own.find((entry) => entry.variant === result.variant) ?? own.find((entry) => !entry.variant);
  if (!guide) return [];
  const words = labels(lang);
  const part = (name: string) => name[0].toUpperCase() + name.slice(1);
  const label = (key: string) => {
    if (!words[key]) throw new Error(`labels.json has no ${key} (${lang})`);
    return words[key];
  };
  const copy = explainCopy(lang).facts;
  const risk = guide.risk === 'none' ? undefined : (words[`guide.risk.${part(guide.risk)}.${part(guide.who)}`] ?? label(`guide.risk.${part(guide.risk)}`));
  return [
    { label: copy.effort, value: [...(hasFix && guide.who === 'tunero' ? [] : [`guide.who.${part(guide.who)}`]), `guide.time.${part(guide.time)}`, `guide.cost.${part(guide.cost)}`].map(label).join(', '), note: copy.estimate },
    ...(risk ? [{ label: copy.risk, value: risk }] : []),
  ];
}

/**
 * What the app's code says about a change it builds on the PC, which is not in the catalog. BuiltTweakFactsTests writes the
 * file from that code and fails when the two differ. "sometimes": for some of the changes with this page.
 */
type Built = { risk: string[]; fixes?: string[]; impact?: number } & Partial<Record<'restart' | 'signOut' | 'bootCritical' | 'preview' | 'undocumented', 'always' | 'sometimes'>>;
function builtTweak(id: string): Built {
  const facts = (readJson('website/src/lib/built-tweaks.json') as Record<string, Built>)[id];
  if (!facts) throw new Error('No catalog tweak and no line in built-tweaks.json: run the core tests once with PCO_UPDATE_DOCS=1');
  return facts;
}

/** The rating of a fix: that of the check it fixes, but not more than the app gives the fix itself. */
function fixRating(lang: Lang, id: string): { check: string; level: number } | undefined {
  const { fixes, impact } = builtTweak(id);
  const level = fixes && ratingOf(lang, fixes[0]).level;
  return level && impact ? { check: fixes[0], level: Math.min(level, impact) } : undefined;
}

function ratingFact(lang: Lang, id: string): Fact[] {
  const copy = explainCopy(lang).facts;
  const { entry, level, unrated } = ratingOf(lang, id);
  if (unrated) return [{ label: copy.rating, value: t(lang).board.unrated, note: t(lang).board[unrated] }];
  if (!entry || level === undefined) return [];
  const base = entry.otherwise?.impact ?? level;
  const basis = entry.basis ? copy[entry.basis as 'measured' | 'situational' | 'disputed'] : undefined;
  const value = isCheck(id) && level > 0 ? copy.upTo(copy.of5(level)) : base > 0 ? copy.of5(base) : copy.none;
  // "Depends on the PC" says nothing about an effect that is not there.
  const facts: Fact[] = [{ label: copy.rating, value, note: base > 0 ? basis : undefined }];
  if (entry.otherwise) facts.push({ label: copy.onSome, value: copy.of5(level), note: entry.otherwise.reason });
  return facts;
}

function tweakFacts(lang: Lang, id: string, tweak: CatalogTweak | undefined): Fact[] {
  const copy = explainCopy(lang).facts;
  const words = labels(lang);
  const risk = (name: string) => words[`risk.${name[0].toUpperCase()}${name.slice(1)}`];
  const about = (preview: unknown, undocumented: unknown): Fact[] => [
    ...(preview ? [{ label: words['badge.preview'], value: copy.preview }] : []),
    ...(undocumented ? [{ label: copy.documented, value: copy.undocumented }] : []),
  ];
  if (tweak) {
    const boot = tweak.bootCritical || tweak.actions.some((action) => action.type === 'bcd');
    return [
      ...ratingFact(lang, tweak.id),
      { label: copy.risk, value: risk(boot ? 'expert' : tweak.risk) },
      { label: copy.active, value: tweak.restart ? copy.restart : tweak.signOut ? copy.signOut : copy.now },
      ...about(tweak.preview, tweak.undocumented),
    ];
  }
  const built = builtTweak(id);
  const rating = fixRating(lang, id);
  const waits = built.restart ? ([built.restart, copy.restart] as const) : built.signOut ? ([built.signOut, copy.signOut] as const) : undefined;
  return [
    ...(rating ? [{ label: copy.rating, value: copy.upTo(copy.of5(rating.level)) }] : []),
    { label: copy.risk, value: built.risk.map(risk).join(copy.sometimes) },
    // What a startup entry or a priority does shows at the next start of Windows or of the program: "at once" would be wrong.
    ...(waits ? [{ label: copy.active, value: waits[0] === 'always' ? waits[1] : copy.inSomeCases(waits[1]) }] : []),
    ...about(built.preview === 'always', built.undocumented),
  ];
}

/** How to undo a change the app builds on the PC: the app's sentences where they always hold, the site's own where only some need it. */
function builtUndo(lang: Lang, id: string): string[] {
  const built = builtTweak(id);
  const copy = explainCopy(lang).undo;
  const always = (name: 'restart' | 'signOut' | 'bootCritical' | 'preview') => built[name] === 'always';
  return [
    ...undoTexts({ id, actions: [], restart: always('restart'), signOut: always('signOut'), bootCritical: always('bootCritical'), preview: always('preview') }, lang),
    ...(built.restart === 'sometimes' ? [copy.restartSometimes] : []),
    ...(built.signOut === 'sometimes' ? [copy.signOutSometimes] : []),
  ];
}

const summaryOf = (lang: Lang, id: string) => {
  const page = pageText(lang, id);
  return isCheck(id) ? outcomesOf(id, page)[0].summary : linesFor(page.sections[0].nodes, page, { status: 'Info', variant: 'default' }).join('\n').trim();
};

/** The summary without marks: what a check reports, for the words the search finds it by. */
export const summaryText = (lang: Lang, id: string) => plain(summaryOf(lang, id), lang);

function descriptionOf(lang: Lang, id: string): string {
  if (!isCheck(id)) return summaryText(lang, id);
  const about = checkAbout[id];
  if (!about) throw new Error('Say in src/i18n/check-about.ts what this check looks at and why it matters');
  return about[lang === 'de' ? 1 : 0];
}

const titleOf = (lang: Lang, id: string) => pageText(lang, id).title;

/** The addresses a page cites that few others do: two pages that share one are about the same thing. */
const citedBy = new Map<string, string[]>();
for (const id of pageIds) for (const source of new Set(sourceLines('en', id))) citedBy.set(source, [...(citedBy.get(source) ?? []), id]);

/** Pages that belong to this one, closest first: what fixes it, what excludes it, what it names, what it shares. */
export function relatedIds(id: string, most = 6): string[] {
  const score = new Map<string, number>();
  const add = (other: string, points: number) => {
    if (other !== id && pageIds.includes(other)) score.set(other, (score.get(other) ?? 0) + points);
  };
  const own = tweaksOf(id);
  const docsOf = (tweakId: string) => {
    const tweak = allTweaks.find((x) => x.id === tweakId);
    return tweak ? (tweak.docs ?? tweak.id) : tweakId;
  };
  for (const tweak of own) {
    for (const check of (tweak.fixes as string[] | undefined) ?? []) add(check, 100);
    for (const other of tweak.conflictsWith ?? []) add(docsOf(other), 80);
  }
  for (const tweak of allTweaks) {
    if (((tweak.fixes as string[] | undefined) ?? []).includes(id)) add(tweak.docs ?? tweak.id, 100);
    if ((tweak.conflictsWith ?? []).some((other) => docsOf(other) === id)) add(tweak.docs ?? tweak.id, 80);
  }
  // A page that names another one by its title or id, in either direction.
  const text = read(`${docsDir}/en/${id}.md`);
  for (const other of pageIds) {
    const title = titleOf('en', other);
    if (title.length >= 12 && text.includes(title)) add(other, 60);
    if (titleOf('en', id).length >= 12 && read(`${docsDir}/en/${other}.md`).includes(titleOf('en', id))) add(other, 40);
  }
  const keys = new Set(own.flatMap(registryKeys));
  if (keys.size > 0) {
    const sharing = allTweaks.filter((tweak) => registryKeys(tweak).some((key) => keys.has(key)));
    if (sharing.length <= 12) for (const tweak of sharing) add(tweak.docs ?? tweak.id, 20);
  }
  for (const source of sourceLines('en', id)) {
    const others = citedBy.get(source) ?? [];
    if (others.length <= 8) for (const other of others) add(other, 10);
  }
  // The pages for what the app changes from its own lists (services, features, priorities), each alone in its theme.
  if (id.endsWith('.change')) for (const other of pageIds) if (other.endsWith('.change')) add(other, 5);
  const theme = isCheck(id) ? checkTheme(id) : tweakTheme(id);
  // Within its theme, a page with the same rating is the better neighbour; it only breaks ties and fills up.
  for (const other of pageIds) if (isCheck(other) === isCheck(id) && (isCheck(id) ? checkTheme(other) : tweakTheme(other)) === theme) add(other, 1);
  return [...score]
    .sort((a, b) => b[1] - a[1] || pageIds.indexOf(a[0]) - pageIds.indexOf(b[0]))
    .slice(0, most)
    .map(([other]) => other);
}

export const linkTo = (lang: Lang, id: string): PageLink => ({ href: docPage(lang, id), title: titleOf(lang, id) });

function build(lang: Lang, id: string): ExplainPage {
  const copy = explainCopy(lang);
  const words = labels(lang);
  const page = pageText(lang, id);
  const check = isCheck(id);
  const found = check ? outcomesOf(id, page) : [];
  const main: Case = found[0]?.cases[0] ?? { status: 'Info', variant: 'default' };
  const sources = sourceLines(lang, id);
  const options = { sources: sources.length, onlySome: copy.only };
  const html = (nodes: PageText['sections'][number]['nodes'], result: Case) => blocks(linesFor(nodes, page, result), lang, options);
  const parts = sectionsOf(lang, id);
  const sections = parts.map((part) => ({ id: part.id, heading: part.heading, html: html(part.nodes, main) }));

  const ownTitle = (result: Case) => linesFor(page.otherTitles, page, result).find((line) => line.startsWith('# '));
  // What an unread result is called only names the subject, which the page does already.
  const neutral = ownTitle({ status: 'Unknown', variant: 'default' });
  const other = found.slice(1).map((outcome): OtherOutcome => {
    const result = outcome.cases[0];
    const own = ownTitle(result);
    const title = own === neutral ? undefined : own;
    const details = parts.flatMap((part, i): ExplainSection[] => {
      // A result with nothing to do needs no steps.
      if (outcome.status === 'Ok' && (part.id === 'fix' || part.id === 'check')) return [];
      const own = html(part.nodes, result);
      const extra = part.id === 'fix' ? (own.join() === sections[i].html.join() ? [] : own) : own.filter((block) => !sections[i].html.includes(block));
      return extra.length > 0 ? [{ id: part.id, heading: part.heading, html: extra }] : [];
    });
    return {
      status: words[`status.${outcome.status}`],
      title: title && plain(title.slice(2).replace(/\s*\{\{\w+\}\}/g, ''), lang),
      html: blocks(outcome.summary.split('\n'), lang, options),
      details,
    };
  });

  const tweaks = tweaksOf(id);
  const hasFix = /^::: if fix\s*$/m.test(read(`${docsDir}/${lang}/${id}.md`));
  const theme = check ? checkTheme(id) : tweakTheme(id);
  const themeName = check ? copy.checkThemes[theme as keyof typeof copy.checkThemes] : words[`category.${theme}`];
  if (!themeName) throw new Error(`The theme ${theme} has no name (${lang})`);
  const summary = summaryOf(lang, id);
  const rating: Rating = check || tweaks.length > 0 ? ratingOf(lang, check ? id : tweaks[0].id) : { level: fixRating(lang, id)?.level };
  const result: ExplainPage = {
    id,
    kind: check ? 'check' : 'tweak',
    title: page.title,
    path: docPage('en', id),
    status: main.status,
    description: descriptionOf(lang, id),
    summary: blocks(summary.split('\n'), lang, options),
    theme,
    themeName,
    level: rating.level ? (rating.entry?.otherwise ? copy.facts.upTo(String(rating.level)) : String(rating.level)) : undefined,
    facts: check
      ? [...ratingFact(lang, id), ...effort(lang, id, main, hasFix), ...(hasFix ? [{ label: copy.facts.fix, value: copy.facts.fixButton }] : [])]
      : tweakFacts(lang, id, tweaks[0]),
    changes: check ? [] : tweaks.length > 0 ? tweaks.map((tweak) => ({ subject: tweaks.length > 1 ? tweak.subject : undefined, items: changes(tweak, lang) })) : undefined,
    userScope: tweaks.some((tweak) => tweak.scope === 'user' || tweak.actions.some((action) => action.hive === 'user')) ? words['changes.userScope'] : undefined,
    dependsOnScan: id.startsWith('fix.'),
    undo: check ? [] : tweaks.length > 0 ? undoTexts(tweaks[0], lang) : builtUndo(lang, id),
    sections: sections.filter((section) => section.html.length > 0),
    outcomes: other,
    sources: sources.map((source) => inline(source, lang)),
    related: relatedIds(id).map((x) => linkTo(lang, x)),
    gaps: false,
    edit: docSource(lang, id),
  };
  result.gaps = JSON.stringify([result.summary, result.sections, result.outcomes]).includes('class=\\"gap\\"');
  return result;
}

const built = new Map<string, ExplainPage>();
export function explainPage(lang: Lang, id: string): ExplainPage {
  const key = `${lang}/${id}`;
  if (!built.has(key)) {
    try {
      built.set(key, build(lang, id));
    } catch (error) {
      throw new Error(`${docsDir}/${lang}/${id}.md: ${(error as Error).message}`, { cause: error });
    }
  }
  return built.get(key)!;
}

export const checkIds = pageIds.filter(isCheck);
export const tweakIds = pageIds.filter((id) => !isCheck(id));

/** The pages of one list by theme, by title within a theme. */
export function themes(lang: Lang, kind: 'tweak' | 'check'): Theme[] {
  const ids = kind === 'check' ? checkIds : tweakIds;
  const pages = ids.map((id) => explainPage(lang, id)).sort((a, b) => a.title.localeCompare(b.title, lang));
  const names = kind === 'check' ? [...Object.keys(checkThemes), 'other'] : tweakOrder;
  return names
    .map((id) => ({ id, name: '', pages: pages.filter((page) => page.theme === id) }))
    .filter((theme) => theme.pages.length > 0)
    .map((theme) => ({ ...theme, name: theme.pages[0].themeName }));
}
