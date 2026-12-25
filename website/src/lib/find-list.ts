// The list the search loads (lib/find.ts), built from the same pages as the site.
import type { Lang } from '../i18n/index.ts';
import { registryKeys } from './changes.ts';
import { explainPage, pageIds, summaryText } from './explain.ts';
import type { FindEntry } from './find.ts';
import { leftOutIds, leftOutPage } from './left-out.ts';
import { allTweaks, isCheck, readJson } from './repo.ts';

export function findList(lang: Lang): FindEntry[] {
  const words = readJson('src/Optimizer.Core/Catalog/Data/search.json').keywords as Record<string, string[]>;
  const other: Lang = lang === 'en' ? 'de' : 'en';
  const pages = pageIds.map((id): FindEntry => {
    const page = explainPage(lang, id);
    const tweaks = allTweaks.filter((tweak) => (tweak.docs ?? tweak.id) === id);
    const names = tweaks.flatMap((tweak) => [tweak.id, ...registryKeys(tweak), ...tweak.actions.map((action) => action.name ?? ''), tweak.subject ?? '']);
    return {
      k: isCheck(id) ? 'check' : 'tweak',
      i: id,
      t: page.title,
      s: page.description,
      r: isCheck(id) ? summaryText(lang, id) : undefined,
      w: [...new Set([explainPage(other, id).title, ...(words[id] ?? []), ...tweaks.flatMap((tweak) => words[tweak.id] ?? []), ...names])].filter(Boolean).join(' '),
    };
  });
  const left = leftOutIds().map((id): FindEntry => {
    const page = leftOutPage(lang, id);
    return { k: 'leftOut', i: id, t: page.title, s: page.short, w: [leftOutPage(other, id).title, leftOutPage('en', id).about, ...page.keywords].join(' ') };
  });
  return [...pages, ...left];
}
