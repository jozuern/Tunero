// What the demo desktop shows in one language, read from the repository at build time: the scenario, the app's strings,
// the copy, the trust items and the changelog. It changes only with a deploy, so it is not written into every page's
// HTML: astro.config.mjs serves it as the module virtual:desktop-data/<lang>, which the island of that language
// imports (desktop/DesktopEn.svelte, DesktopDe.svelte) and the browser caches with the scripts.
import { buildDemo } from './demo.ts';
import { appString, changelog, download, packages, repo, support } from './repo.ts';
import { t, localPath, type Lang } from '../i18n/index.ts';
import desktopEn from '../i18n/desktop-en.ts';
import desktopDe from '../i18n/desktop-de.ts';
import { appKeys, type AppStrings } from '../desktop/app/appKeys.ts';

export function desktopData(lang: Lang) {
  const copy = t(lang);
  const details = localPath(lang, '/classic/');
  const question = (index: number) => `${details}#${copy.faq.items[index].id}`;
  const faqIndex = (id: string) => {
    const index = t('en').faq.items.findIndex((item) => item.id === id);
    if (index < 0) throw new Error(`The question ${id} is gone, and Start's search links to it`);
    return index;
  };
  return {
    lang,
    demo: buildDemo(lang),
    copy: lang === 'de' ? desktopDe : desktopEn,
    app: Object.fromEntries(appKeys.map((key) => [key, appString(key, lang)])) as AppStrings,
    trust: { intro: copy.trust.intro, items: copy.trust.items },
    winget: packages.winget.live ? packages.winget.commands[0] : undefined,
    changelog: { entries: changelog(3), href: `${repo}/blob/main/CHANGELOG.md` },
    links: {
      download,
      repo,
      details,
      faq: `${details}#faq`,
      smartscreen: `${details}#smartscreen`,
      packages: `${details}#download`,
      ratings: `${details}#ratings`,
      tweaks: localPath(lang, '/tweaks/'),
      checks: localPath(lang, '/checks/'),
      leftOut: localPath(lang, '/left-out/'),
      versions: question(faqIndex('windows')),
      remove: question(faqIndex('remove')),
      issues: `${repo}/issues/new/choose`,
      support: support.kofi,
      privacy: lang === 'de' ? '/de/datenschutz/' : '/privacy/',
      legal: lang === 'de' ? '/de/impressum/' : '/legal/',
    },
  };
}

export type DesktopData = ReturnType<typeof desktopData>;
/** Where the desktop's links lead: the download, the repository, and the pages around the demo. */
export type Links = DesktopData['links'];
