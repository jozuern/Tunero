// What a tweak writes, as its explanation page on the site lists it ("What changes"): read from the catalog, so the
// page cannot say another value than the app sets. A kind of action this file does not know stops the build.
import type { Lang } from '../i18n/index.ts';
import { explainCopy } from '../i18n/explain.ts';
import { labels, type CatalogTweak, type TweakAction } from './repo.ts';

export interface Change {
  /** Where: a registry key, a service, a power plan setting. */
  where: string;
  /** The value's name there, when it has one. */
  name?: string;
  /** What it is set to. */
  to: string;
  /** The registry type ("DWORD"). */
  kind?: string;
  /** What Windows has there by itself, where the catalog has it with a source. */
  usual?: string;
  /** `where` and `name` are paths and names from Windows, not words. */
  code: boolean;
}

const hives: Record<string, string> = { machine: 'HKLM', user: 'HKCU', signInScreen: 'HKU\\.DEFAULT' };
const kinds: Record<string, string> = { dword: 'DWORD', qword: 'QWORD', string: 'SZ', expandString: 'EXPAND_SZ', multiString: 'MULTI_SZ', binary: 'BINARY' };
/** Windows' own power modes (the overlay a tweak chooses). */
const modes: Record<string, 'efficiency'> = { '961cc777-2547-4f9d-8174-7d86181b8a7a': 'efficiency' };

/** A value as the app writes it: a large number also in hex, as guides write it. */
const show = (value: unknown): string => {
  if (Array.isArray(value)) return value.map(show).join(', ');
  if (typeof value === 'number' && value >= 0x10000) return `${value} (0x${value.toString(16).toUpperCase()})`;
  return String(value);
};

export function changes(tweak: CatalogTweak, lang: Lang): Change[] {
  const words = labels(lang);
  const own = explainCopy(lang).changes;
  const label = (key: string, ...args: string[]) => {
    if (!words[key]) throw new Error(`labels.json has no ${key} (${lang})`);
    return words[key].replace(/\{(\d)\}/g, (_, i: string) => args[Number(i)] ?? '');
  };
  const state = (name: string) => label(`state.${name[0].toUpperCase()}${name.slice(1)}`);
  const onOff = (on: unknown) => state(on ? 'on' : 'off');
  const plain = (where: string, to: string): Change => ({ where, to, code: false });
  const text = (action: TweakAction, key: string): string => {
    const value = action[key];
    if (typeof value !== 'string') throw new Error(`${tweak.id}: a ${action.type} action without ${key}`);
    return value;
  };

  return tweak.actions.flatMap((action): Change[] => {
    const key = () => {
      const hive = hives[text(action, 'hive')];
      if (!hive) throw new Error(`${tweak.id}: unknown hive ${action.hive}`);
      return `${hive}\\${text(action, 'path')}`;
    };
    switch (action.type) {
      case 'registry': {
        const kind = kinds[text(action, 'kind')];
        if (!kind) throw new Error(`${tweak.id}: unknown registry type ${action.kind}`);
        const usual = action.windowsDefault;
        return [
          {
            where: key(),
            name: action.name || own.defaultValue,
            to: action.value === '' ? own.empty : show(action.value),
            kind,
            usual: usual && (usual.delete ? own.notSet : usual.value === '' ? own.empty : show(usual.value)),
            code: true,
          },
        ];
      }
      case 'registryToken':
        return [{ where: key(), name: text(action, 'name'), to: `${text(action, 'token')}=${show(action.value)};`, code: true }];
      case 'registryBits':
        return [{ where: key(), name: text(action, 'name'), to: own.bitsSet(show(action.set)), kind: 'DWORD', code: true }];
      case 'registryBinaryBits':
        return [{ where: key(), name: text(action, 'name'), to: own.bitsCleared(text(action, 'clear')), kind: 'BINARY', code: true }];
      case 'service':
        return [plain(label('target.service', text(action, 'name')), state(text(action, 'startType')))];
      case 'scheduledTask':
        return [plain(label('target.task', text(action, 'path')), state(action.enabled ? 'enabled' : 'disabled'))];
      case 'powerScheme':
        return [
          action.activate
            ? plain(label('target.activePowerPlan'), label(`value.plan.${text(action, 'activate')}`))
            : plain(label('target.activePowerPlan'), own.planCopy(text(action, 'name'), label(`value.plan.${text(action, 'duplicateFrom')}`))),
        ];
      case 'powerSetting':
        return (['ac', 'dc'] as const)
          .filter((side) => action[side] !== undefined)
          .map((side) => ({ where: own.plan[side], name: `${text(action, 'subgroup')} ${text(action, 'setting')}`, to: show(action[side]), code: true }));
      case 'powerMode': {
        const mode = modes[text(action, 'overlay')];
        if (!mode) throw new Error(`${tweak.id}: a power mode without a name: ${action.overlay}`);
        return [plain(label('target.powerMode'), own.modes[mode])];
      }
      case 'hibernation':
        return [plain(label('target.hibernation'), onOff(action.enabled))];
      case 'memoryCompression':
        return [plain(label('target.memoryCompression'), onOff(action.enabled))];
      case 'reservedStorage':
        return [plain(label('target.reservedStorage'), onOff(action.enabled))];
      case 'bcd':
        return [plain(label('target.boot', text(action, 'element')), action.delete ? own.removed : show(action.value))];
      case 'nvidiaDrs': {
        const id = Number(action.settingId).toString(16).toUpperCase().padStart(8, '0');
        return [plain(label('target.nvidiaGlobalNamed', label(`nvidia.setting.${id}`), `0x${id}`), show(action.value))];
      }
      case 'nicProperty':
        return Object.entries({ ...(action.properties as object), ...(action.dwords as object) }).map(([name, value]) => ({ where: own.adapter, name, to: show(value), code: true }));
      case 'dns':
      case 'dns6':
        return [plain(action.type === 'dns' ? own.dns : own.dns6, text(action, 'servers') === 'dhcp' ? own.automatic : text(action, 'servers').replace(/,/g, ', '))];
      case 'dohAutoUpgrade':
        return [plain(label('target.doh'), `${onOff(action.autoUpgrade)}: ${show(action.servers)}`)];
      case 'accessibilityShortcut': {
        const feature = text(action, 'feature');
        const name = own.shortcuts[feature];
        if (!name) throw new Error(`${tweak.id}: an accessibility shortcut without a name: ${feature}`);
        return [plain(label('target.shortcut', name), onOff(action.shortcut))];
      }
      case 'systemParameter':
        return [plain(label(`target.${text(action, 'parameter')}`), `${show(action.value)} ms`)];
      default:
        throw new Error(`${tweak.id}: the site cannot describe a ${action.type} action (lib/changes.ts)`);
    }
  });
}

/** The registry keys a tweak writes, to find the tweaks that belong together. */
export const registryKeys = (tweak: CatalogTweak): string[] => [
  ...new Set(tweak.actions.filter((a) => a.path && a.hive).map((a) => `${a.hive}\\${a.path}`.toLowerCase())),
];

/** What Undo does with a tweak, in the app's words (TweakItemViewModel.Document has the same order). */
export function undoTexts(tweak: Pick<CatalogTweak, 'id' | 'actions' | 'reversibility' | 'restart' | 'signOut' | 'bootCritical' | 'preview' | 'tried'>, lang: Lang): string[] {
  const words = labels(lang);
  const keys = [
    tweak.reversibility === 'reinstall' ? 'undo.reinstall' : tweak.reversibility === 'permanent' ? 'undo.permanent' : 'undo.reversible',
    tweak.restart && 'undo.restart',
    tweak.signOut && 'undo.signOut',
    (tweak.bootCritical || tweak.actions.some((a) => a.type === 'bcd')) && 'undo.bootCritical',
    tweak.preview && (tweak.tried ? 'preview.warningTried' : 'preview.warning'),
  ].filter((key): key is string => Boolean(key));
  return keys.map((key) => {
    if (!words[key]) throw new Error(`labels.json has no ${key} (${lang})`);
    return words[key];
  });
}
