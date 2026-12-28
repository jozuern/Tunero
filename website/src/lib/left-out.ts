// The tweaks Tunero leaves out on purpose, as pages under /left-out/{id}/: the names, short reasons and search words of
// the app's list (Catalog/Data/notincluded.json) with the full reason and the sources of docs/not-included.md.
import { createHash } from 'node:crypto';
import { localPath, type Lang } from '../i18n/index.ts';
import { leftOutGerman } from '../i18n/left-out-de.ts';
import { inline, plain } from './page-text.ts';
import { read, readJson, repo } from './repo.ts';

export interface LeftOut {
  id: string;
  title: string;
  path: string;
  /** The short reason, as the app's search shows it. */
  short: string;
  /** The full reason as HTML. On a German page without a translation: none, see `english`. */
  reason?: string;
  /** The English reason, for a German page that has no translation of it. */
  english?: string;
  /** The row's own name for the tweak, which is English. On a German page only the values and settings in it, if it has any. */
  about?: string;
  sources: { name: string; url: string }[];
  /** An earlier version of the app had it, so someone can still have it on. */
  removed: boolean;
  theme: string;
  keywords: string[];
  edit: string;
}

type Entry = { id: string; doc: string; title: Record<Lang, string>; reason: Record<Lang, string>; keywords: string[] };
const entries = () => readJson('src/Optimizer.Core/Catalog/Data/notincluded.json').entries as Entry[];

/** A link in Markdown, with an address that can hold brackets: cc976120(v=technet.10). */
const link = /\[([^\]]+)\]\(((?:[^()\s]|\([^()\s]*\))+)\)/g;

export interface Row {
  name: string;
  /** The reason, its links replaced by source numbers. */
  text: string;
  sources: { name: string; url: string }[];
  removed: boolean;
}

/** The rows of the document's tables. A removed tweak has its sources in a column of their own, the others in the text. */
export function rows(document = read('docs/not-included.md')): Row[] {
  return document.split(/^## /m).slice(1).flatMap((section) => {
    const removed = section.startsWith('Removed in');
    return section
      .split('\n')
      .filter((line) => line.startsWith('| ') && !line.startsWith('| Tweak |'))
      .map((line): Row => {
        // A cell can hold an escaped pipe.
        const [name, reason, cited] = line.slice(1, line.lastIndexOf('|')).split(/(?<!\\)\|/).map((cell) => cell.trim().replaceAll('\\|', '|'));
        const sources: Row['sources'] = [];
        const number = (_: string, label: string, url: string) => {
          let at = sources.findIndex((source) => source.url === url);
          if (at < 0) at = sources.push({ name: label, url }) - 1;
          return `[${at + 1}]`;
        };
        const text = reason
          // "documented ([Microsoft](address))." reads as "documented [1]."; other words in the brackets stay.
          .replace(/\((\[[^\]]+\]\((?:[^()\s]|\([^()\s]*\))+\)(?:, )?)+\)/g, (group) => group.slice(1, -1).replace(/, /g, ' '))
          .replace(link, number);
        for (const m of (cited ?? '').matchAll(link)) number(m[0], m[1], m[2]);
        return { name, text, sources, removed };
      });
  });
}

/** Names of products and features, which look like the name of a value. */
const products = new Set(['SmartScreen', 'PowerShell', 'ViVeTool', 'ProBalance', 'WordPad']);
/** Names of values and commands that do not look like one. */
const plainNames = new Set(['IDLEDISABLE', 'disabledynamictick', 'useplatformtick', 'tscsyncpolicy', 'numproc', 'netplwiz']);

/**
 * The values, settings and commands in a row's name: "TCPNoDelay under the network interface keys" is "TCPNoDelay".
 * Without the id a tweak had in an earlier Tunero (`power.coreParkingOff`), which tells a visitor nothing.
 */
export function valueNames(name: string): string[] {
  // "(`id`: value, value)" lists values that are written like words.
  const listed = [...name.matchAll(/`: ([^)]+)\)/g)].flatMap((m) => m[1].split(', '));
  const ids = [...name.matchAll(/`([^`]+)`/g)].map((m) => m[1]).filter((id) => !/^[a-z]+\.[a-z]\w*$/i.test(id));
  const words = name
    .replace(/`[^`]*`(?:: [^)]+)?/g, '')
    .split(/[\s,()"]+/)
    .filter((word) => (/[a-z][A-Z]|\w_\w|\w\\\w/.test(word) && !products.has(word)) || plainNames.has(word));
  return [...new Set([...words, ...ids, ...listed])];
}

/** What a German text was translated from, short enough to compare by eye. */
export const digest = (english: string) => createHash('sha256').update(english).digest('hex').slice(0, 12);

const themeNames: Record<string, Record<Lang, string>> = {
  games: { en: 'Frame rate and latency', de: 'FPS und Latenz' },
  power: { en: 'Processor and power', de: 'CPU und Energie' },
  graphics: { en: 'Graphics card', de: 'Grafikkarte' },
  security: { en: 'Protection', de: 'Schutz' },
  network: { en: 'Network', de: 'Netzwerk' },
  windows: { en: 'Windows, services and memory', de: 'Windows, Dienste und RAM' },
  privacy: { en: 'Privacy and AI', de: 'Datenschutz und KI' },
  media: { en: 'Windows install media', de: 'Windows-Installationsmedien' },
  other: { en: 'More', de: 'Weitere' },
};
/** The ids per theme. One the list gains and nobody sorted yet stands under "More". */
const themeIds: Record<string, string[]> = {
  games: ['mmcss', 'win32PrioritySeparation', 'dynamicTick', 'globalTimerResolution', 'fullscreenOptimizationsGlobal', 'realtimePriority', 'affinity', 'liveProcessRules', 'platformTick', 'hpetBios', 'xboxModeFps', 'texturePacks', 'stretchedResolution', 'trimScripts'],
  power: ['coreParkingOff', 'minProcessorState100', 'idleDisable', 'smtOff', 'modernStandbyOff', 'processorCount', 'undervoltPresets'],
  graphics: ['nvidiaHidden', 'nvidiaUltraLowLatency', 'overlayTestMode'],
  security: ['mitigationsOff', 'smartScreenOff', 'securityOff', 'uacOff', 'executionPolicy', 'autologon', 'takeOwnership', 'smartAppControlOff', 'systemRestoreOff', 'wpbtOff', 'lockScreenOff'],
  network: ['teredoOff', 'tcpNoDelay', 'ipv6Off', 'netshTcp', 'standbyNetworkOff', 'mtuTtl', 'qosReserve', 'hostsTelemetry'],
  windows: ['8dot3Off', 'spoolerManual', 'svchostSplit', 'searchIndexingOff', 'resetBase', 'faultTolerantHeapOff', 'registryCleaning', 'startupDelay', 'shutdownTimeouts', 'automaticMaintenanceOff', 'pagingExecutive', 'largeSystemCache', 'prefetchOff', 'viveTool', 'serviceLists', 'errorReportingSpeed', 'pageFileOff', 'ramCleaner', 'storeRemoved', 'startUserInfoHidden'],
  privacy: ['handwritingSharingOff', 'paintAiValues', 'textImageGeneration', 'edgeRewards', 'gdid', 'turnOffWindowsCopilot'],
  media: ['mediaRemoveParts', 'mediaDeviceEncryptionOff'],
};

export const leftOutPath = (lang: Lang, id: string) => localPath(lang, `/left-out/${id}/`);
export const leftOutIds = () => entries().map((entry) => entry.id);

let all: Row[] | undefined;
export function leftOutPage(lang: Lang, id: string): LeftOut {
  all ??= rows();
  const entry = entries().find((x) => x.id === id);
  if (!entry) throw new Error(`notincluded.json has no ${id}`);
  const found = all.filter((row) => row.name.startsWith(entry.doc));
  if (found.length !== 1) throw new Error(`${found.length} rows of docs/not-included.md begin with "${entry.doc}" (${id})`);
  const [row] = found;
  const german = lang === 'de' ? leftOutGerman[id] : undefined;
  const text = lang === 'en' ? row.text : german?.of === digest(row.text) ? german.text : undefined;
  return {
    id,
    title: entry.title[lang],
    path: leftOutPath('en', id),
    short: entry.reason[lang],
    reason: text && inline(text, lang, row.sources.length),
    english: text === undefined ? inline(row.text, 'en', row.sources.length) : undefined,
    about: lang === 'en' ? plain(row.name, lang) : valueNames(row.name).join(', ') || undefined,
    sources: row.sources,
    removed: row.removed,
    theme: Object.keys(themeIds).find((theme) => themeIds[theme].includes(id)) ?? 'other',
    keywords: entry.keywords,
    edit: `${repo}/blob/main/docs/not-included.md`,
  };
}

export function leftOutThemes(lang: Lang): { id: string; name: string; pages: LeftOut[] }[] {
  const pages = leftOutIds()
    .map((id) => leftOutPage(lang, id))
    .sort((a, b) => a.title.localeCompare(b.title, lang));
  return Object.keys(themeNames)
    .map((id) => ({ id, name: themeNames[id][lang], pages: pages.filter((page) => page.theme === id) }))
    .filter((theme) => theme.pages.length > 0);
}

/** What the app offers instead, or has about the same subject: explanation pages by left-out tweak. */
const instead: Record<string, string[]> = {
  mmcss: ['network.throttlingIndex'],
  mitigationsOff: ['F31.memoryIntegrity'],
  smartScreenOff: ['P.protection'],
  securityOff: ['P.protection', 'P.updates'],
  overlayTestMode: ['gpu.mpoOff'],
  fullscreenOptimizationsGlobal: ['gpu.windowedOptimizations'],
  coreParkingOff: ['power.gamingPlan', 'power.balancedPlan'],
  minProcessorState100: ['power.gamingPlan'],
  idleDisable: ['power.gamingPlan', 'F23.throttling'],
  spoolerManual: ['service.change'],
  searchIndexingOff: ['service.change'],
  nvidiaHidden: ['nvidia.gameProfile', 'A.rebar'],
  nvidiaUltraLowLatency: ['nvidia.lowLatencyOn'],
  tcpNoDelay: ['network.nagleOff'],
  netshTcp: ['network.nagleOff', 'network.nicPowerSavingOff'],
  ipv6Off: ['network.preferIpv4'],
  realtimePriority: ['priority.change'],
  liveProcessRules: ['priority.change'],
  affinity: ['priority.change'],
  registryCleaning: ['startup.delete'],
  paintAiValues: ['ai.paintOff'],
  startupDelay: ['F16.startupPrograms'],
  pageFileOff: ['memory.pagefileSystemManaged'],
  systemRestoreOff: ['P.rescue'],
  uacOff: ['P.protection'],
  prefetchOff: ['memory.sysmainOff'],
  pagingExecutive: ['F21.leftovers'],
  largeSystemCache: ['F21.leftovers'],
  automaticMaintenanceOff: ['F21.leftovers'],
  hpetBios: ['F21.leftovers'],
  platformTick: ['F21.leftovers'],
  trimScripts: ['storage.trimOn'],
  hostsTelemetry: ['privacy.telemetryOff'],
  gdid: ['privacy.telemetryOff'],
  errorReportingSpeed: ['privacy.errorReportingOff'],
  serviceLists: ['service.change'],
};
export const insteadOf = (id: string): string[] => instead[id] ?? [];
/** The left-out tweaks that belong to an explanation page, the other way round. */
export const leftOutFor = (page: string): string[] => leftOutIds().filter((id) => insteadOf(id).includes(page));
