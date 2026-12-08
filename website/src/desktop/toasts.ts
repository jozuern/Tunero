// Where the demo PC's notifications come from: each from something Tunero can turn off (a tweak or a startup program).
// Toasts.svelte shows them and the phone strip counts them, both from this one list.
import type { DesktopStrings } from '../i18n/desktop-en.ts';
import type { DesktopStore } from './store.svelte.ts';
import { toastingStartup } from './startup.ts';
import type { IconName } from './icons.ts';

export type ToastKey = keyof DesktopStrings['toasts'];

export interface ToastSource {
  key: ToastKey;
  icon: IconName;
  /** True while the change that stops it is not applied. */
  live: () => boolean;
  /** What the shatter looks for when the change behind the toast is applied (store.svelte.ts). */
  mark: Record<string, string>;
}

const startupLive = (store: DesktopStore, id: string) => () => !store.applied({ kind: 'startup', id });

export function toastSources(store: DesktopStore): ToastSource[] {
  return [
    { key: 'tips', icon: 'lightbulbBig', live: () => store.active('tips-toasts'), mark: { 'data-effect': 'tips-toasts' } },
    { key: 'cloud', icon: 'cloud', live: startupLive(store, toastingStartup.cloud), mark: { 'data-change': `startup:${toastingStartup.cloud}` } },
    { key: 'feedback', icon: 'star', live: () => store.active('feedback-toast'), mark: { 'data-effect': 'feedback-toast' } },
    { key: 'launcher', icon: 'games', live: startupLive(store, toastingStartup.launcher), mark: { 'data-change': `startup:${toastingStartup.launcher}` } },
    { key: 'updater', icon: 'sync', live: startupLive(store, toastingStartup.updater), mark: { 'data-change': `startup:${toastingStartup.updater}` } },
  ];
}
