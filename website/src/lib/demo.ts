// The demo PC: what the scan finds on it and what Tunero can change there, each with the desktop effect it drives.
// Titles, everyday words, ratings, conditions and registry values come from the catalog; an id that no longer exists
// fails the build.
import {
  catalogTweak,
  checkConstant,
  checkCount,
  checkImpacts,
  doc,
  docPage,
  effort,
  holds,
  inboxApp,
  labels,
  lookAreas,
  plainText,
  symptom,
  symptomCount,
  tweakCategory,
  tweakImpactOn,
  tweakSets,
  tweakTitle,
  type CatalogTweak,
  type CheckStatus,
  type Facts,
  type Symptom,
  type TweakAction,
} from './repo.ts';
import { changes } from './changes.ts';
import { t, type Lang } from '../i18n/index.ts';

/** Something the visitor sees on the demo desktop until the changes behind it are applied. */
export type Effect =
  | 'tips-toasts'
  | 'start-recommended'
  | 'search-highlights'
  | 'feedback-toast'
  | 'explorer-sync-ad'
  | 'start-account'
  | 'tray'
  | 'start-app'
  | 'refresh-rate'
  | 'turbo'
  | 'none';

export interface Write {
  /** A registry value (HKCU\...\Name) or a setting described in words. */
  where: string;
  /** True for a registry value, which the dive can show. */
  registry: boolean;
  /** The value on the demo PC before the change. */
  from: string;
  to: string;
}

/** What something is called: its exact name (the full view), everyday words and what people will notice (the simple one). */
export interface Words {
  title: string;
  plain: string;
  notice: string;
}

export interface DemoItem extends Words {
  id: string;
  summary: string;
  /** Rating for games, 0 to 5; the app shows it for findings and tweaks only. */
  impact: number;
  /** Why the rating is higher on the demo PC than on most PCs, in the app's words. */
  ratingReason?: string;
  /** measured, situational or disputed for a tweak; empty for the rest. */
  basis: string;
  /** The sources of its explanation page, and that page on this site; empty for apps and startup programs. */
  sources: string[];
  page: string;
  writes: Write[];
  effect: Effect;
  /** The category label of a tweak, as the app groups it; empty for the rest. */
  category?: string;
  /** What the change is called where that is not the item's own name: the fix of a finding, a program turned off. */
  change?: Words;
  /** Works only after the next sign-in, so nothing on the desktop may answer it at once. */
  signOut?: boolean;
  /** Windows has it like this by itself: the row says so and has no switch. */
  alreadySet?: boolean;
  /** The catalog recommends it on the demo PC: part of what the Overview's button improves. */
  recommended?: boolean;
  /** The parts of Windows that look different afterwards (LookChange.cs): Taskbar, Start. */
  looks?: string[];
}

export interface DemoFinding extends DemoItem {
  /** apply: Tunero changes it; tweak: a tweak fixes it; startup: the Startup page does; own: only the owner of the PC can. */
  fix: 'apply' | 'tweak' | 'startup' | 'own';
  /** The tweak behind a `tweak` fix. */
  tweak?: string;
  /** What an own step asks of people: where, how long, what it costs. */
  effort?: string;
}

/** A set of the simple view of Windows tweaks, with the ids of what fits the demo PC. */
export interface DemoSet {
  id: string;
  title: string;
  text: string;
  tweaks: string[];
  more: string[];
}

export interface DemoSymptom extends Symptom {
  id: string;
  /** The ids of the demo PC's findings among its steps. */
  found: string[];
}

export interface Demo {
  checksRun: number;
  findings: DemoFinding[];
  tweaks: DemoItem[];
  sets: DemoSet[];
  apps: DemoItem[];
  startup: DemoItem[];
  /** The startup check reports from more than this many programs on (StartupCountCheck.Threshold). */
  startupThreshold: number;
  /** The tiles under "Does something bother you?", with the scan's findings that belong to each and the first steps the app takes. */
  symptoms: DemoSymptom[];
  /** How many the app lists. */
  symptomCount: number;
  /** The app's tag on a change that waits for the next sign-in. */
  signOutTag: string;
}

/**
 * The scenario. The two problems Tunero fixes are of the kind the scan rates high, and turbo restore carries the rating
 * the catalog gives it on a PC whose power plan blocks turbo, which this one does. The memory speed is a step only the
 * PC's owner can take, in the BIOS. `pc` is what the scan read, by the catalog's names: which tweaks fit, which of them
 * Tunero recommends and how it rates them follows from the catalog's own conditions on it.
 */
export const scenario = {
  pc: {
    'os.edition': 'Professional',
    'os.build': 26300,
    'ucpd.running': true,
    'gpu.hasDiscrete': true,
    'display.autoHdr': false,
    'cpu.x3dMultiCcd': false,
    'power.personality': 'balanced',
    'gamedvr.backgroundRecording': false,
    'finding.F6.turbo.problem': true,
    'finding.F18.trim.problem': false,
  } as Facts,
  findings: [
    { id: 'A.xmp', status: 'Problem' as CheckStatus, impact: 3, fix: 'own' as const, effect: 'none' as Effect },
    { id: 'F1.refresh', status: 'Problem' as CheckStatus, impact: 5, fix: 'apply' as const, effect: 'refresh-rate' as Effect },
    { id: 'F6.turbo', status: 'Problem' as CheckStatus, impact: 4, fix: 'tweak' as const, tweak: 'power.turboRestore', effect: 'turbo' as Effect },
    { id: 'F16.startupPrograms', status: 'Info' as CheckStatus, impact: 1, fix: 'startup' as const, effect: 'tray' as Effect },
  ],
  /** What the demo desktop shows of a tweak. The rest of the sets changes Windows in places the demo does not have. */
  effects: {
    'power.turboRestore': 'turbo',
    'privacy.suggestionsOff': 'tips-toasts',
    'personalize.startRecommendedOff': 'start-recommended',
    'privacy.searchHighlightsOff': 'search-highlights',
    'privacy.feedbackNotificationsOff': 'feedback-toast',
    'explorer.syncProviderNotificationsOff': 'explorer-sync-ad',
    'focus.startAccountNotificationsOff': 'start-account',
  } as Record<string, Effect>,
  apps: [
    'Microsoft.BingNews',
    'Microsoft.BingWeather',
    'Microsoft.MicrosoftOfficeHub',
    'Microsoft.MicrosoftSolitaireCollection',
    'Clipchamp.Clipchamp',
    'Microsoft.BingSearch',
  ],
  symptoms: ['gamesStutter', 'slowPc', 'slowStart', 'driveFull', 'loudOrHot', 'crashes'],
};

const refresh = { current: '60', max: '144' };
/** DDR5-6000 modules on an AMD board, running at the standard speed. */
const memory = { rated: '6000', configured: '4800', profileName: 'EXPO' };
/** The demo PC's power plan keeps the processor below its turbo clock: both settings F6.turbo reads are off. */
const power = { maxState: '99 %' };
/** Where Windows keeps which programs of the Run key start (StartupScanner.cs). */
const startupApproved = 'HKCU\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\Run';
/** How many first steps of a symptom the demo lists. */
const firstSteps = 5;

/** What a catalog action changes on the demo PC, as the app's detail pane lists it. */
function demoWrites(tweak: CatalogTweak, lang: Lang): Write[] {
  const copy = t(lang).demo;
  const words = labels(lang);
  return tweak.actions.map((a): Write => {
    if (a.type === 'registry' && a.path && a.name)
      return { where: `${a.hive === 'user' ? 'HKCU' : 'HKLM'}\\${a.path}\\${a.name}`, registry: true, from: demoFrom(a, copy.notSet), to: String(a.value) };
    if (a.type === 'powerSetting' && a.setting === 'PROCTHROTTLEMAX')
      return { where: copy.power.maxState, registry: false, from: power.maxState, to: `${a.ac} %` };
    if (a.type === 'powerSetting' && a.setting === 'PERFBOOSTMODE' && a.ac === 2)
      return { where: copy.power.boostMode, registry: false, from: copy.power.boostOff, to: copy.power.boostOn };
    // The rest in the words of the explanation pages.
    const [change] = changes({ ...tweak, actions: [a] }, lang);
    if (a.type === 'registryToken') return { where: `${change.where}\\${change.name}`, registry: true, from: copy.notSet, to: change.to };
    if (a.type === 'powerScheme') return { where: change.where, registry: false, from: words['value.plan.balanced'], to: change.to };
    if (a.type === 'accessibilityShortcut') return { where: change.where, registry: false, from: words['state.On'], to: change.to };
    throw new Error(`${tweak.id}: the demo cannot show a ${a.type} action`);
  });
}

/** The value a registry action replaces on the demo PC: what Windows ships with, where the catalog knows it. */
function demoFrom(a: TweakAction, notSet: string): string {
  if (a.windowsDefault) return a.windowsDefault.delete ? notSet : String(a.windowsDefault.value);
  if (a.value === 0) return '1';
  if (a.value === 1) return '0';
  return notSet;
}

/** Whether Windows ships with what the tweak sets: a missing value counts as what it means. */
const isWindowsDefault = (tweak: CatalogTweak) =>
  tweak.actions.every((a) => a.windowsDefault !== undefined && String(a.windowsDefault.delete ? a.missingMeans : a.windowsDefault.value) === String(a.value));

/** Whether the demo PC is one the tweak is for (its appliesTo). */
const fits = ({ appliesTo }: CatalogTweak, pc: Facts) =>
  (appliesTo?.formFactor ?? 'desktop') === 'desktop' && Number(pc['os.build']) >= (appliesTo?.minBuild ?? 0) && (!appliesTo?.when || holds(appliesTo.when, pc));

export function buildDemo(lang: Lang, s: typeof scenario = scenario): Demo {
  const copy = t(lang).demo;
  const words = (id: string, title: string): Words => {
    const plain = plainText(id, lang);
    return { title, plain: plain.title, notice: plain.notice };
  };

  const sets = tweakSets(lang).map((set): DemoSet => {
    const here = (ids: string[]) => ids.filter((id) => fits(catalogTweak(id), s.pc));
    return { ...set, tweaks: here(set.tweaks), more: here(set.more) };
  });
  // On a PC for games their set comes first, as in the app.
  sets.sort((a, b) => Number(b.id === 'games') - Number(a.id === 'games'));

  const fixes = s.findings.flatMap((f) => ('tweak' in f && f.tweak ? [f.tweak] : []));
  const ids = [...new Set([...fixes, ...sets.flatMap((set) => [...set.tweaks, ...set.more])])];
  for (const id of Object.keys(s.effects)) if (!ids.includes(id)) throw new Error(`The demo desktop shows ${id}, but no set has it`);
  const tweaks = ids.map((id): DemoItem => {
    const tweak = catalogTweak(id);
    const rated = tweakImpactOn(id, s.pc, lang);
    const page = doc(id, lang);
    const effect = s.effects[id] ?? 'none';
    if (effect !== 'none' && tweak.signOut) throw new Error(`${id} works only after a sign-out, so the desktop cannot answer it at once`);
    const alreadySet = isWindowsDefault(tweak);
    return {
      id,
      ...words(id, tweakTitle(id, lang)),
      summary: page.summary,
      sources: page.sources,
      page: docPage(lang, id),
      impact: rated?.impact ?? tweak.impact.gaming,
      ratingReason: rated?.reason,
      basis: tweak.impact.basis,
      writes: demoWrites(tweak, lang),
      effect,
      category: tweakCategory(id, lang),
      signOut: tweak.signOut,
      alreadySet: alreadySet || undefined,
      recommended: (!alreadySet && tweak.recommendWhen !== undefined && holds(tweak.recommendWhen, s.pc)) || undefined,
      looks: lookAreas(id),
    };
  });

  const findings = s.findings.map((f): DemoFinding => {
    if (!checkImpacts(f.id).includes(f.impact)) throw new Error(`${f.id} cannot rate ${f.impact}`);
    const vars: Record<string, string> =
      f.id === 'F1.refresh' ? { display: copy.display, ...refresh } : f.id === 'A.xmp' ? memory : { count: String(copy.startup.length) };
    const page = doc(f.id, lang, { status: f.status, vars });
    return {
      id: f.id,
      ...words(f.id, page.title.replace(/\s*\{\{\w+\}\}/g, '')),
      summary: page.summary,
      impact: f.impact,
      basis: '',
      sources: page.sources,
      page: docPage(lang, f.id),
      writes: f.fix === 'apply' ? [{ where: copy.refreshWhere, registry: false, from: `${refresh.current} Hz`, to: `${refresh.max} Hz` }] : [],
      effect: f.effect,
      fix: f.fix,
      tweak: 'tweak' in f ? f.tweak : undefined,
      change: f.fix === 'apply' ? words('fix.refreshRate', doc('fix.refreshRate', lang).title) : undefined,
      effort: f.fix === 'own' ? effort(f.id, lang) : undefined,
    };
  });
  // A finding fixed by a tweak writes what that tweak writes.
  for (const f of findings) if (f.tweak) f.writes = tweaks.find((x) => x.id === f.tweak)!.writes;

  /** An app or a startup program: only its name, no page and no rating. */
  const named = (id: string, title: string, effect: Effect): DemoItem => ({ id, title, plain: title, notice: '', summary: '', impact: 0, basis: '', sources: [], page: '', writes: [], effect });
  const apps = s.apps.map((name) => named(name, inboxApp(name, lang), 'start-app'));
  const off = words('startup.off', doc('startup.runkey', lang).title);
  const startup = copy.startup.map(
    (name, i): DemoItem => ({
      ...named(`startup-${i + 1}`, name, 'tray'),
      change: { title: `${off.title}: ${name}`, plain: `${off.plain}: ${name}`, notice: off.notice },
      writes: [{ where: `${startupApproved}\\${name}`, registry: true, from: labels(lang)['state.Enabled'], to: labels(lang)['state.Disabled'] }],
    }),
  );
  // The demo PC needs the startup finding, so it starts with more programs on than the check allows.
  const startupThreshold = checkConstant('F16.startupPrograms', 'Threshold');
  if (startup.length <= startupThreshold) throw new Error(`The demo PC has ${startup.length} startup programs, but F16.startupPrograms reports only from ${startupThreshold + 1}`);

  return {
    checksRun: checkCount(lang),
    findings,
    tweaks,
    sets,
    apps,
    startup,
    startupThreshold,
    symptoms: s.symptoms.map((id) => {
      const entry = symptom(id, lang);
      const found = entry.steps.filter((step) => findings.some((f) => f.id === step.id)).map((step) => step.id);
      return { ...entry, id, found, steps: entry.steps.filter((step) => !found.includes(step.id)).slice(0, firstSteps) };
    }),
    symptomCount: symptomCount(),
    signOutTag: labels(lang)['badge.signOut'],
  };
}
