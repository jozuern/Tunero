import type { DemoItem } from '../../lib/demo.ts';
import type { AppKey } from './appKeys.ts';

/** The groups of the app's list of tweaks in its order (MainViewModel.TweakList.cs, TweakSections.cs), named by the app's own texts. */
const order = [
  'Tweaks_GroupRecommended',
  'Tweaks_GroupGames',
  'Tweaks_SectionPerformance',
  'Tweaks_SectionNetwork',
  'Tweaks_SectionBackground',
  'Tweaks_SectionPrivacy',
  'Tweaks_SectionSecurity',
  'Tweaks_SectionDesktop',
  'Tweaks_SectionBrowser',
] as const satisfies readonly AppKey[];

type GroupKey = (typeof order)[number];

const groupOf = (item: DemoItem) =>
  item.recommended ? 'Tweaks_GroupRecommended' : item.impact > 0 ? 'Tweaks_GroupGames' : `Tweaks_Section${item.section![0].toUpperCase()}${item.section!.slice(1)}`;

/** The groups that have a tweak, each with the ones that matter most for games first. */
export function tweakGroups(tweaks: DemoItem[]): { key: GroupKey; items: DemoItem[] }[] {
  const groups = order.map((key) => ({ key, items: tweaks.filter((t) => groupOf(t) === key).sort((a, b) => b.impact - a.impact) }));
  if (groups.reduce((sum, g) => sum + g.items.length, 0) !== tweaks.length) throw new Error('A tweak of the demo is in no group');
  return groups.filter((g) => g.items.length > 0);
}
