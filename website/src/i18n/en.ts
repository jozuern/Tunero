// The English copy of the classic page and the pages around it (the demo desktop has desktop-en.ts). de.ts has the same shape (Strings), so a missing key fails the type check.

/** A paragraph with links in it: plain text and links, in reading order. */
export type Rich = (string | { text: string; href: string; lang?: 'en' | 'de' })[];

/** One fact of "Why trust it", shared by the classic page and the desktop's Explorer window. */
export interface TrustItem {
  title: string;
  body: string;
  /** A command that checks the fact, shown as code after the body. */
  code?: string;
  link?: { label: string; href: string };
}

const repo = 'https://github.com/jozuern/Tunero';

const en = {
  lang: 'en' as const,
  meta: {
    title: 'Tunero, the PC optimizer for Windows 11',
    description:
      'Tunero scans your Windows 11 PC for what slows games down, explains every change with sources and can undo every setting it changes. Free, open source, signed.',
  },
  /** The first link of the start page, for keyboards and screen readers: past the demo PC to the page that reads as a document. */
  skip: 'Skip to details and FAQ',
  /** The name of that page (the classic page, /classic/) wherever the site links to it. */
  details: 'Details and FAQ',
  noscript: 'The demo PC needs JavaScript. Everything about Tunero is also on one page:',
  /** The skip link on a page that is already the classic page or one of its neighbours. */
  skipContent: 'Skip to content',
  notFound: {
    title: 'Page not found',
    body: 'This address does not exist on tunero.dev.',
    home: 'Go to the start page',
  },
  demo: {
    notSet: 'not set',
    display: 'Display 1',
    refreshWhere: 'Display 1: refresh rate',
    power: {
      maxState: 'Power plan, plugged in: Maximum processor state',
      boostMode: 'Power plan, plugged in: Processor performance boost mode',
      boostOff: 'Disabled',
      boostOn: 'Aggressive',
    },
    startup: ['Game launcher', 'Chat', 'RGB control', 'Cloud sync', 'Updater', 'Music', 'Peripheral tool', 'Screenshot tool', 'Voice chat'],
  },
  classic: {
    claim: 'Built to be the only PC optimizer you need.',
    lead: 'Tunero scans your PC for what costs your games frame rate and fixes what it can. It is built to replace the tweak tools, debloat scripts, startup managers and cleaners you would otherwise collect. Every change is explained with sources, and every setting it changes is backed up first and can be undone. It also has profiles for laptops and office PCs.',
    nav: 'Site',
    demo: 'Open the demo PC',
    /** The jump links under the lead: the page is long on a phone. */
    sections: { label: 'On this page', download: 'Download', trust: 'Why trust it', ratings: 'Ratings', faq: 'Questions' },
    /** A screenshot of the real app under the lead: phones get no demo PC, so this is what they see of Tunero. */
    shot: {
      alt: "Tunero's Overview after a scan: one sentence on what needs you, a button for the settings Tunero can improve, a list of what is left to do, and tiles for what bothers you, such as games that stutter.",
      caption: 'The Overview after a scan of our test PC, a virtual machine.',
      full: 'Open it full size',
    },
    languages: 'Language',
    /** The language switch: the short name and the full one of each language. */
    english: { short: 'EN', name: 'English' },
    german: { short: 'DE', name: 'Deutsch' },
  },
  download: {
    title: 'Download',
    button: 'Download Tunero.exe',
    facts: (version: string) => `Version ${version} for Windows 11 25H2 or newer, x64. English and German. Open source (GPL‑3.0‑only).`,
    changes: "What's new",
    signed: 'Code signed since version 1.2.3. SmartScreen may still warn on the first start.',
    signedLink: 'Why?',
    /** Shown under the button once it was clicked, with a link to the SmartScreen answer. */
    started: 'The download has started. Windows warns when you start it?',
    startedLink: 'Here is what to do',
    /** On a device that is not a Windows PC (a phone, a Mac): what it cannot do, and the link to send to the PC. */
    other: 'Tunero runs on Windows 11 PCs only. Send yourself the link and download it there.',
    share: 'Send the link to your PC',
    shareCopied: 'Link copied. Open it on your Windows PC.',
    firstStart: 'On the first start you can install it (Program Files and a Start menu entry) or just run it from where it is.',
    managers: 'With a package manager',
    copy: 'Copy',
    copied: 'Copied',
    releases: 'All releases',
  },
  trust: {
    title: 'Why you can trust it',
    intro: 'Tunero needs administrator rights, because most settings apply to the whole PC. Here is what stands behind it, and how to check it yourself.',
    items: [
      {
        title: 'Code signed',
        body: 'Since version 1.2.3 Tunero.exe is signed with a Certum certificate. Windows shows the publisher, Open Source Developer Joshua Zürn, under Properties > Digital Signatures, or in PowerShell:',
        code: 'Get-AuthenticodeSignature Tunero.exe',
        link: { label: 'How releases are signed', href: `${repo}#code-signing` },
      },
      {
        title: 'Open source',
        body: 'The app, its tests, its explanation pages and this website are on GitHub under the GPL‑3.0‑only. There is no paid version. Each release is built on GitHub from a tagged commit, which you can verify:',
        code: 'gh attestation verify Tunero.exe --repo jozuern/Tunero',
        link: { label: 'Source code', href: repo },
      },
      {
        title: 'No telemetry',
        body: 'No account, no ads, no background service, no tray icon. At start Tunero asks GitHub for a new version, which you can turn off. Otherwise it goes online only for things you start or turn on, such as app installs.',
        link: { label: 'Everything the app sends, and to whom', href: `${repo}/blob/main/docs/PRIVACY.md` },
      },
      {
        title: 'Every setting it changes can be undone',
        body: 'Tunero backs up each setting before it changes it, and creates a restore point before the first change when System Protection is on. The Changes page undoes any change, also after a restart or an update. What cannot be brought back, such as removed apps or deleted files, the app tells you before.',
        link: { label: 'How this was tested, with the numbers', href: '/undo-test/' },
      },
      {
        title: 'What it leaves out on purpose',
        body: 'Some popular tweaks are not offered because they do harm or nothing, such as realtime priority for games or registry cleaning. Search for one in the app and it tells you why.',
        link: { label: 'The full list, with sources', href: '/left-out/' },
      },
    ] satisfies TrustItem[] as TrustItem[],
  },
  board: {
    title: 'Only problems the scan finds rate 5. No tweak does.',
    body: (tweaks: number, matter: number) => [
      'Checks and tweaks share one scale from 0 to 5. The biggest gains come from problems the scan finds, such as a monitor below its refresh rate or a laptop that plays on battery. The app shows the number as bars with a word, from Small to Very large.',
      `${matter} of the ${tweaks} tweaks can matter for games, some only on certain PCs: Restore processor turbo rates 3 where the power plan holds the processor at its base clock, and 0 everywhere else. The app rates each tweak for your PC.`,
    ],
    all: (checks: number, tweaks: number) => `All ${checks} checks and ${tweaks} tweaks, each rated one at its highest rating. Every name links to its explanation page with sources.`,
    rowLabel: (level: number) => `Rated ${level}`,
    checks: 'Problems the scan finds',
    top: 'It fixes them or tells you how.',
    tweaks: 'Tweaks',
    measured: 'measured',
    disputed: 'disputed',
    /** A tweak that rates higher on some PCs, with its rating elsewhere. */
    some: (base: number) => `on some PCs, otherwise ${base}`,
    /**
     * Where a tweak rates higher, by the reasonKey of its override in the catalog. The app's own sentences speak of
     * the PC it runs on, which the site cannot know, so these name the condition instead. A missing key fails the build.
     */
    when: {
      'impact.turboCapped': 'Higher where processor boost is blocked: the processor stays at its base clock under load.',
      'impact.fromPowerSaver': 'Higher on a PC that uses a power saver plan.',
      'impact.hagsFrameGen': 'Higher on graphics cards with DLSS Frame Generation, which needs this setting.',
      'impact.x3dGameMode': "Higher on a Ryzen X3D with two chiplets: AMD's driver needs Game Mode to keep games on the chiplet with the extra cache.",
      'impact.backgroundRecording': 'Higher while background recording is on.',
      'impact.integratedGraphics': 'Higher on a PC without a dedicated graphics card.',
      'impact.noMbec': 'Higher on processors without hardware support for memory integrity (MBEC/GMET), where Windows emulates it.',
    } as Record<string, string>,
    /** A check that also gives lower ratings, such as 0 for a laptop on battery. */
    also: (levels: string) => `also ${levels}, depending on what it finds`,
    zeroNamed: 'Popular gaming tweaks with disputed evidence. Offered, but rated 0; their pages explain why.',
    zeroRest: (count: number) => `Plus ${count} more, mostly for privacy, the browser and Windows. They do not promise frame rate.`,
    unrated: 'Not on the scale',
    access: 'Security features that strict anti-cheats check before a game starts. If one is missing, those games can refuse to start.',
    ownCost: 'A Windows protection. It can cost a few percent in games limited by the processor; the app names the cost and advises to keep it on.',
    critical: 'Marked Critical instead of rated, because it is about the stability of the processor.',
    protection: 'About whether the PC is protected and can be rescued, not about frames per second.',
  },
  faq: {
    title: 'Questions',
    items: [
      {
        id: 'faster',
        q: 'Will it make my games faster?',
        a: 'When the scan finds a real problem, often noticeably: a monitor stuck at 60 Hz, a laptop that plays on battery, or memory without its XMP or EXPO profile. Most tweaks are about privacy and Windows and are rated 0 for games. "Before and after" under Games measures what a change brings in your own games.',
      },
      {
        id: 'laptop',
        q: 'Is it useful without games, on a laptop for example?',
        a: 'Yes. On the first start Tunero asks what the PC is for. On a laptop without a graphics card of its own it suggests Office, or Older PC when it has little memory. There is also Battery, and Quiet and cool. Free up space, Startup and Apps work the same whatever you choose.',
      },
      {
        id: 'smartscreen',
        q: 'Why does Windows warn when I start it?',
        a: 'SmartScreen warns about programs that not many people have run yet, signed or not. Click More info: it names the publisher, Open Source Developer Joshua Zürn. Then click Run anyway.',
      },
      {
        id: 'smartappcontrol',
        q: 'What if Smart App Control blocks it?',
        a: 'Smart App Control is stricter than SmartScreen and blocks unsigned apps that Microsoft does not know yet. Tunero is signed since 1.2.3 and should pass; if it blocked an older version, get the current release. If it blocks that one too, leave Smart App Control on: it protects your PC. Check the signature of the file under Properties > Digital Signatures, and report the version to us.',
        link: { label: 'Report it on GitHub', href: `${repo}/issues/new/choose` },
      },
      {
        id: 'admin',
        q: 'Why does it need administrator rights?',
        a: 'Most settings it changes apply to the whole PC. Its data folder is locked to administrators.',
      },
      {
        id: 'home',
        q: 'Does it work on Windows 11 Home?',
        a: 'Yes. A few tweaks need Group Policy and are offered only on Pro and up. Home has been tested less than Pro so far.',
      },
      {
        id: 'windows',
        q: 'Which Windows versions does it run on?',
        a: 'Windows 11 25H2 or newer, on a PC with an x64 processor from Intel or AMD. On 24H2 it still starts, so changes made there can be undone, but Home and Pro 24H2 get no more updates: update Windows first. It does not run on Windows 10, older versions of Windows 11 or ARM.',
      },
      {
        id: 'remove',
        q: 'Can I remove it completely?',
        a: 'Settings > Uninstall offers to undo every change first, then removes Tunero with its data folder and entries, also a copy from winget, Chocolatey or Scoop. For a copy installed in Program Files, Uninstall under Windows Settings > Apps does the same. If you remove a copy from winget, Chocolatey or Scoop there or with the package manager directly, your changes and the data folder stay: first undo the changes on the Changes page and turn off Apply my changes again in Settings.',
      },
      {
        id: 'help',
        q: 'Something does not work. Where do I report it?',
        a: 'In the app, Settings > Diagnostics opens the bug form on GitHub with your version and Windows build filled in. After a crash Tunero offers the same. You need a GitHub account for it. Ideas are welcome too. Please report security problems privately through the security advisories on GitHub, not in a public issue.',
        link: { label: 'Open a bug report or an idea on GitHub', href: `${repo}/issues/new/choose` },
      },
    ] as { id: string; q: string; a: string; /** A link after the answer. */ link?: { label: string; href: string } }[],
  },
  footer: {
    label: 'Project links',
    license: 'Free software under the GPL‑3.0‑only.',
    version: (version: string) => `Tunero ${version}.`,
    links: {
      releases: 'Releases',
      changelog: 'Changelog',
      source: 'Source code',
      kofi: 'Support on Ko-fi',
      sponsors: 'GitHub Sponsors',
      privacy: 'Privacy',
      legal: 'Legal notice',
    },
  },
  privacy: {
    title: 'Privacy',
    metaTitle: 'Privacy, Tunero',
    description: 'Privacy policy for tunero.dev.',
    intro: [
      'This policy covers the website tunero.dev. What the Tunero app itself sends is in the ',
      { text: 'privacy policy of the app', href: `${repo}/blob/main/docs/PRIVACY.md` },
      '.',
    ] satisfies Rich as Rich,
    controller: 'Controller',
    email: 'Email',
    sections: (email: string): { heading: string; paragraphs: Rich[] }[] => [
      {
        heading: 'In short',
        paragraphs: [
          ['This website sets no cookies, uses no analytics and no ads, and loads no fonts, scripts or images from other servers. It is made of static files.'],
          ['The website follows the language setting of your browser (German pages when it prefers German over English) and keeps the language you switch to yourself. The demo PC on the start page keeps the theme you pick, whether you turned its animation effects and its sound on or off, whether you have seen its start animation, whether you ran the scan, whether it shows the simple or the full view, which window was in front, and what you changed on it. What is kept stays in the storage of your browser and is never sent anywhere. Storing it needs no consent under § 25 (2) no. 2 TDDDG, because the website needs it to work the way you set it; you can delete it at any time in the site data of your browser.'],
        ],
      },
      {
        heading: 'Hosting on GitHub Pages',
        paragraphs: [
          [
            'The website is hosted on GitHub Pages, a service of GitHub, Inc., 88 Colin P. Kelly Jr. St., San Francisco, CA 94107, USA. When you open a page, GitHub processes your IP address to deliver it and, by its own account, stores it for security purposes. The legal basis is Art. 6(1)(f) GDPR: a legitimate interest in providing the website securely and reliably. GitHub participates in the EU-U.S. Data Privacy Framework and also uses the European Commission\'s standard contractual clauses. See the ',
            { text: 'GitHub Privacy Statement', href: 'https://docs.github.com/en/site-policy/privacy-policies/github-general-privacy-statement' },
            '.',
          ],
        ],
      },
      {
        heading: 'Domain and email at Cloudflare',
        paragraphs: [
          [
            `The domain tunero.dev is managed through Cloudflare, Inc. Cloudflare answers the DNS queries for the domain but does not deliver the pages. When you write to ${email}, Cloudflare Email Routing forwards the message to my mailbox. I use what you send only to answer you (Art. 6(1)(b) and (f) GDPR) and delete the message once it is dealt with and no retention duty applies. See the `,
            { text: 'Cloudflare Privacy Policy', href: 'https://www.cloudflare.com/privacypolicy/' },
            '.',
          ],
        ],
      },
      {
        heading: 'Links to other sites',
        paragraphs: [
          ['The download, the source code and the releases are on GitHub, and support goes through Ko-fi or GitHub Sponsors. When you follow one of these links, that provider\'s privacy policy applies.'],
        ],
      },
      {
        heading: 'Your rights',
        paragraphs: [
          [
            `You have the right of access, rectification, erasure and restriction of processing, the right to data portability, and the right to object to processing based on legitimate interest (Art. 15 to 21 GDPR). Write to ${email}. You can also complain to a data protection authority, for example the `,
            { text: 'State Commissioner for Data Protection and Freedom of Information Baden-Württemberg', href: 'https://www.baden-wuerttemberg.datenschutz.de/' },
            '.',
          ],
        ],
      },
    ],
  },
  legal: {
    title: 'Legal notice',
    metaTitle: 'Legal notice, Tunero',
    description: 'Legal notice (Impressum) for tunero.dev.',
    intro: [
      'Information under § 5 of the German Digital Services Act (DDG). The ',
      { text: 'German version', href: '/de/impressum/', lang: 'de' },
      ' is the binding one.',
    ] satisfies Rich as Rich,
    operator: 'Operator',
    contact: 'Contact',
    email: 'Email',
    responsible: 'Responsible for the content under § 18 (2) MStV',
  },
};

export type Strings = Omit<typeof en, 'lang'> & { lang: 'en' | 'de' };
export default en;
