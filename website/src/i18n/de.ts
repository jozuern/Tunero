import type { Rich, Strings, TrustItem } from './en.ts';

const repo = 'https://github.com/jozuern/Tunero';

const de: Strings = {
  lang: 'de',
  meta: {
    title: 'Tunero, der PC-Optimierer für Windows 11',
    description:
      'Tunero prüft deinen Windows-11-PC auf das, was Spiele bremst, erklärt jede Änderung mit Quellen und kann jede Einstellung, die es ändert, rückgängig machen. Kostenlos, quelloffen, signiert.',
  },
  skip: 'Zu Details und FAQ',
  details: 'Details und FAQ',
  noscript: 'Der Demo-PC braucht JavaScript. Alles über Tunero steht auch auf einer Seite:',
  skipContent: 'Zum Inhalt',
  notFound: {
    title: 'Seite nicht gefunden',
    body: 'Diese Adresse gibt es auf tunero.dev nicht.',
    home: 'Zur Startseite',
  },
  demo: {
    notSet: 'nicht gesetzt',
    display: 'Bildschirm 1',
    refreshWhere: 'Bildschirm 1: Refresh-Rate',
    power: {
      maxState: 'Energiesparplan, Netzbetrieb: Maximaler Leistungszustand des Prozessors',
      boostMode: 'Energiesparplan, Netzbetrieb: Leistungssteigerungsmodus für Prozessoren',
      boostOff: 'Deaktiviert',
      boostOn: 'Aggressiv',
    },
    startup: ['Spiele-Launcher', 'Chat', 'RGB-Steuerung', 'Cloud-Sync', 'Updater', 'Musik', 'Zubehör-Tool', 'Screenshot-Tool', 'Sprachchat'],
  },
  classic: {
    claim: 'Gebaut, damit du nur noch einen PC-Optimierer brauchst.',
    lead: 'Tunero scannt deinen PC nach allem, was dich in Spielen FPS kostet, und behebt, was es kann. Es soll die Tweak-Tools, Debloat-Skripte, Autostart-Manager und Cleaner ersetzen, die du sonst einzeln zusammensuchen müsstest. Jede Änderung ist mit Quellen erklärt, und jede Einstellung, die Tunero ändert, wird vorher gesichert und lässt sich rückgängig machen. Auch für Laptops und Büro-PCs gibt es eigene Profile.',
    nav: 'Website',
    demo: 'Demo-PC öffnen',
    sections: { label: 'Auf dieser Seite', download: 'Download', trust: 'Vertrauen', ratings: 'Wertungen', faq: 'Fragen' },
    shot: {
      alt: 'Die Übersicht von Tunero nach einem Scan: ein Satz dazu, was auf dich wartet, eine Schaltfläche für die Einstellungen, die Tunero verbessern kann, eine Liste mit allem, was noch zu tun ist, und Kacheln für das, was dich stört, zum Beispiel ruckelnde Spiele.',
      caption: 'Die Übersicht nach einem Scan auf unserem Test-PC, einer VM.',
      full: 'In voller Größe öffnen',
    },
    languages: 'Sprache',
    english: { short: 'EN', name: 'English' },
    german: { short: 'DE', name: 'Deutsch' },
  },
  download: {
    title: 'Download',
    button: 'Tunero.exe herunterladen',
    facts: (version) => `Version ${version} für Windows 11 ab 25H2, x64. Deutsch und Englisch. Open Source (GPL‑3.0‑only).`,
    changes: 'Was ist neu',
    signed: 'Signiert seit Version 1.2.3. SmartScreen kann beim ersten Start trotzdem warnen.',
    signedLink: 'Warum?',
    started: 'Der Download läuft. Windows warnt beim Start?',
    startedLink: 'So geht es weiter',
    other: 'Tunero läuft nur auf Windows-11-PCs. Schick dir den Link und lade es dort herunter.',
    share: 'Link an den PC schicken',
    shareCopied: 'Link kopiert. Öffne ihn auf deinem Windows-PC.',
    firstStart: 'Beim ersten Start kannst du Tunero installieren (Programme und Startmenü) oder einfach dort starten, wo die Datei liegt.',
    managers: 'Per Paketmanager',
    copy: 'Kopieren',
    copied: 'Kopiert',
    releases: 'Alle Releases',
  },
  trust: {
    title: 'Warum du Tunero trauen kannst',
    intro: 'Tunero braucht Administratorrechte, weil die meisten Einstellungen für den ganzen PC gelten. Hier steht, was dahintersteckt und wie du es selbst nachprüfst.',
    items: [
      {
        title: 'Signiert',
        body: 'Seit Version 1.2.3 ist Tunero.exe mit einem Certum-Zertifikat signiert. Windows zeigt als Herausgeber Open Source Developer Joshua Zürn an. Du siehst das unter Eigenschaften > Digitale Signaturen oder in PowerShell:',
        code: 'Get-AuthenticodeSignature Tunero.exe',
        link: { label: 'Wie Releases signiert werden (Englisch)', href: `${repo}#code-signing` },
      },
      {
        title: 'Open Source',
        body: 'App, Tests, Erklärseiten und diese Website liegen auf GitHub, unter der GPL‑3.0‑only. Es gibt keine Bezahlversion. Jedes Release baut GitHub aus einem getaggten Commit. Das kannst du nachprüfen:',
        code: 'gh attestation verify Tunero.exe --repo jozuern/Tunero',
        link: { label: 'Quellcode', href: repo },
      },
      {
        title: 'Keine Telemetrie',
        body: 'Kein Konto, keine Werbung, kein Hintergrunddienst, kein Tray-Icon. Beim Start fragt Tunero bei GitHub nach einer neuen Version, das kannst du ausschalten. Sonst geht es nur für Dinge online, die du startest oder einschaltest, etwa App-Installationen.',
        link: { label: 'Alles, was die App sendet, und an wen', href: `${repo}/blob/main/docs/PRIVACY.md#datenschutz` },
      },
      {
        title: 'Jede Einstellung lässt sich rückgängig machen',
        body: 'Tunero sichert jede Einstellung, bevor es sie ändert, und legt vor der ersten Änderung einen Wiederherstellungspunkt an, wenn der Computerschutz an ist. Auf der Seite Änderungen machst du jede Änderung rückgängig, auch nach einem Neustart oder Update. Was sich nicht zurückholen lässt, etwa entfernte Apps oder gelöschte Dateien, sagt die App vorher.',
        link: { label: 'So wurde das getestet, mit Zahlen', href: '/de/undo-test/' },
      },
      {
        title: 'Was bewusst fehlt',
        body: 'Manche beliebten Tweaks gibt es nicht, weil sie schaden oder nichts bringen, etwa Echtzeitpriorität für Spiele oder Registry-Cleaner. Wenn du in der App danach suchst, sagt sie dir, warum.',
        link: { label: 'Die ganze Liste mit Quellen', href: '/de/left-out/' },
      },
    ] satisfies TrustItem[] as TrustItem[],
  },
  board: {
    title: 'Eine 5 bekommen nur Probleme, die der Scan findet. Kein Tweak.',
    body: (tweaks, matter) => [
      'Prüfungen und Tweaks teilen sich eine Skala von 0 bis 5. Am meisten holst du heraus, wenn der Scan ein Problem findet, etwa einen Monitor, der unter seiner Refresh-Rate läuft, oder einen Laptop, der im Akkubetrieb spielt. Die App zeigt die Zahl als Balken mit einem Wort, von Klein bis Sehr groß.',
      `${matter} der ${tweaks} Tweaks können in Spielen etwas bringen, manche nur auf bestimmten PCs: „CPU-Turbo wiederherstellen“ hat eine 3, wenn der Energiesparplan die CPU am Basistakt hält, sonst eine 0. Die App bewertet jeden Tweak für deinen PC.`,
    ],
    all: (checks, tweaks) => `Alle ${checks} Prüfungen und ${tweaks} Tweaks, die bewerteten jeweils bei ihrer höchsten Wertung. Jeder Name führt zu seiner Erklärseite mit Quellen.`,
    rowLabel: (level) => `Wirkung ${level}`,
    checks: 'Probleme, die der Scan findet',
    top: 'Tunero behebt sie oder sagt dir, wie.',
    tweaks: 'Tweaks',
    measured: 'gemessen',
    disputed: 'umstritten',
    some: (base) => `auf manchen PCs, sonst ${base}`,
    when: {
      'impact.turboCapped': 'Höher, wo der CPU-Boost blockiert ist: Die CPU bleibt unter Last beim Basistakt.',
      'impact.fromPowerSaver': 'Höher auf einem PC, der einen Energiesparplan vom Typ „Energiesparmodus“ nutzt.',
      'impact.hagsFrameGen': 'Höher auf Grafikkarten mit DLSS Frame Generation, die diese Einstellung voraussetzt.',
      'impact.x3dGameMode': 'Höher auf einem Ryzen X3D mit zwei Chiplets: AMDs Treiber braucht den Spielmodus, um Spiele auf dem Chiplet mit dem zusätzlichen Cache zu halten.',
      'impact.backgroundRecording': 'Höher, solange die Hintergrundaufnahme an ist.',
      'impact.integratedGraphics': 'Höher auf einem PC ohne eigene Grafikkarte.',
      'impact.noMbec': 'Höher auf CPUs ohne Hardwareunterstützung für die Speicherintegrität (MBEC/GMET), wo Windows sie emuliert.',
    },
    also: (levels) => `je nach Befund auch ${levels}`,
    zeroNamed: 'Beliebte Gaming-Tweaks mit umstrittener Wirkung. Tunero bietet sie an, bewertet sie aber mit 0. Auf ihren Seiten steht, warum.',
    zeroRest: (count) => `Dazu ${count} weitere, meist für Datenschutz, Browser und Windows. Sie versprechen keine FPS.`,
    unrated: 'Nicht auf der Skala',
    access: 'Sicherheitsfunktionen, die strenge Anti-Cheats vor dem Spielstart prüfen. Fehlt eine, können diese Spiele den Start verweigern.',
    ownCost: 'Ein Schutz von Windows. In Spielen, bei denen die CPU bremst, kann er einige Prozent kosten. Die App nennt den Preis und rät, ihn anzulassen.',
    critical: 'Als „Kritisch“ markiert statt bewertet, weil es um die Stabilität des Prozessors geht.',
    protection: 'Sagt, ob der PC geschützt ist und sich retten lässt, nicht, wie viele FPS er schafft.',
  },
  faq: {
    title: 'Fragen',
    items: [
      {
        id: 'schneller',
        q: 'Laufen meine Spiele damit schneller?',
        a: 'Wenn der Scan ein echtes Problem findet, oft deutlich: ein Monitor auf 60 Hz, ein Laptop im Akkubetrieb oder RAM ohne XMP- oder EXPO-Profil. Die meisten Tweaks betreffen Datenschutz und Windows und sind für Spiele mit 0 bewertet. „Vorher und nachher“ unter Spiele misst, was eine Änderung in deinen eigenen Spielen bringt.',
      },
      {
        id: 'laptop',
        q: 'Lohnt sich Tunero auch ohne Spiele, etwa auf einem Laptop?',
        a: 'Ja. Beim ersten Start fragt Tunero, wofür du den PC nutzt. Auf einem Laptop ohne eigene Grafikkarte schlägt es Büro vor, bei wenig RAM „Älterer PC“. Außerdem gibt es Akku sowie „Leise und kühl“. „Platz schaffen“, Autostart und Apps sind bei jeder Wahl gleich.',
      },
      {
        id: 'smartscreen',
        q: 'Warum warnt Windows beim Start?',
        a: 'SmartScreen warnt bei Programmen, die noch nicht viele Leute gestartet haben, auch bei signierten. Unter „Weitere Informationen“ steht der Herausgeber, Open Source Developer Joshua Zürn; klick dann auf „Trotzdem ausführen“.',
      },
      {
        id: 'smartappcontrol',
        q: 'Was, wenn Smart App Control es blockiert?',
        a: 'Smart App Control ist strenger als SmartScreen und blockiert unsignierte Apps, die Microsoft noch nicht kennt. Tunero ist seit 1.2.3 signiert und sollte durchkommen; hat es eine ältere Version blockiert, lade das aktuelle Release. Blockiert es auch das, lass Smart App Control an: Es schützt deinen PC. Prüf die Signatur der Datei unter Eigenschaften > Digitale Signaturen und melde uns die Version.',
        link: { label: 'Auf GitHub melden (Englisch)', href: `${repo}/issues/new/choose` },
      },
      {
        id: 'admin',
        q: 'Warum braucht es Administratorrechte?',
        a: 'Die meisten Einstellungen, die es ändert, gelten für den ganzen PC. Seinen Datenordner können nur Administratoren ändern.',
      },
      {
        id: 'home',
        q: 'Läuft es unter Windows 11 Home?',
        a: 'Ja. Ein paar Tweaks brauchen Gruppenrichtlinien, die es erst ab Pro gibt. Home ist bisher weniger getestet als Pro.',
      },
      {
        id: 'windows',
        q: 'Unter welchen Windows-Versionen läuft es?',
        a: 'Windows 11 ab 25H2, auf einem PC mit x64-CPU von Intel oder AMD. Unter 24H2 startet es noch, damit du dort gemachte Änderungen rückgängig machen kannst; Home und Pro 24H2 bekommen aber keine Updates mehr, also aktualisiere vorher Windows. Windows 10, ältere Versionen von Windows 11 und ARM werden nicht unterstützt.',
      },
      {
        id: 'entfernen',
        q: 'Kann ich es vollständig entfernen?',
        a: '„Deinstallieren“ in den Einstellungen macht auf Wunsch vorher alle Änderungen rückgängig und entfernt dann Tunero samt Datenordner und Einträgen, auch eine Kopie aus winget, Chocolatey oder Scoop. Bei einer im Ordner Programme installierten Kopie macht Deinstallieren unter Windows-Einstellungen > Apps dasselbe. Entfernst du eine Kopie aus winget, Chocolatey oder Scoop dort oder direkt mit dem Paketmanager, bleiben deine Änderungen und der Datenordner bestehen: Mach die Änderungen vorher auf der Seite Änderungen rückgängig und schalte in den Einstellungen „Meine Änderungen erneut anwenden“ aus.',
      },
      {
        id: 'hilfe',
        q: 'Etwas funktioniert nicht. Wo melde ich das?',
        a: 'In der App öffnet Einstellungen > Diagnose das Fehlerformular auf GitHub, mit deiner Version und deinem Windows-Build schon ausgefüllt. Nach einem Absturz bietet Tunero dasselbe an. Du brauchst dafür ein GitHub-Konto. Ideen sind auch willkommen. Sicherheitslücken bitte vertraulich über die Security Advisories auf GitHub melden, nicht als öffentliches Issue.',
        link: { label: 'Fehler oder Idee auf GitHub melden (Englisch)', href: `${repo}/issues/new/choose` },
      },
    ],
  },
  footer: {
    label: 'Projektlinks',
    license: 'Freie Software unter der GPL‑3.0‑only.',
    version: (version) => `Tunero ${version}.`,
    links: {
      releases: 'Versionen',
      changelog: 'Änderungen',
      source: 'Quellcode',
      kofi: 'Auf Ko-fi unterstützen',
      sponsors: 'GitHub Sponsors',
      privacy: 'Datenschutz',
      legal: 'Impressum',
    },
  },
  privacy: {
    title: 'Datenschutz',
    metaTitle: 'Datenschutz, Tunero',
    description: 'Datenschutzerklärung für tunero.dev.',
    intro: [
      'Diese Erklärung gilt für die Website tunero.dev. Was die App Tunero selbst sendet, steht in der ',
      { text: 'Datenschutzerklärung der App', href: `${repo}/blob/main/docs/PRIVACY.md#datenschutz` },
      '.',
    ] satisfies Rich as Rich,
    controller: 'Verantwortlicher',
    email: 'E-Mail',
    sections: (email) => [
      {
        heading: 'Kurz gesagt',
        paragraphs: [
          ['Diese Website setzt keine Cookies, nutzt keine Analyse und keine Werbung und lädt keine Schriften, Skripte oder Bilder von anderen Servern. Sie besteht aus statischen Dateien.'],
          ['Welche Sprache du bekommst, richtet sich nach deinem Browser: Bevorzugt er Deutsch vor Englisch, siehst du die deutschen Seiten. Wechselst du die Sprache selbst, merkt sich die Website das. Der Demo-PC auf der Startseite merkt sich außerdem den gewählten Farbmodus, ob Animationseffekte und Ton an oder aus sind, ob du die Startanimation schon gesehen hast, ob der Scan gelaufen ist, ob die einfache oder die vollständige Ansicht gewählt ist, welches Fenster vorn war und was du am Demo-PC geändert hast. All das bleibt im Speicher deines Browsers und wird nirgendwohin gesendet. Dafür ist nach § 25 Abs. 2 Nr. 2 TDDDG keine Einwilligung nötig, weil die Website diese Angaben braucht, um so zu funktionieren, wie du sie eingestellt hast. Du kannst sie jederzeit in den Websitedaten deines Browsers löschen.'],
        ],
      },
      {
        heading: 'Hosting bei GitHub Pages',
        paragraphs: [
          [
            'Die Website liegt bei GitHub Pages, einem Dienst der GitHub, Inc., 88 Colin P. Kelly Jr. St., San Francisco, CA 94107, USA. Beim Aufruf einer Seite verarbeitet GitHub deine IP-Adresse, um die Seite auszuliefern, und speichert sie laut eigener Angabe aus Sicherheitsgründen. Rechtsgrundlage ist Art. 6 Abs. 1 lit. f DSGVO, mein berechtigtes Interesse an einer sicheren und zuverlässigen Website. GitHub nimmt am EU-US Data Privacy Framework teil und nutzt außerdem die Standardvertragsklauseln der EU-Kommission. Mehr dazu in der ',
            { text: 'Datenschutzerklärung von GitHub', href: 'https://docs.github.com/de/site-policy/privacy-policies/github-general-privacy-statement' },
            '.',
          ],
        ],
      },
      {
        heading: 'Domain und E-Mail bei Cloudflare',
        paragraphs: [
          [
            `Cloudflare, Inc. verwaltet die Domain tunero.dev. Cloudflare beantwortet die DNS-Abfragen für die Domain, liefert aber die Seiten nicht aus. Schreibst du an ${email}, leitet Cloudflare Email Routing die Nachricht an mein Postfach weiter. Ich nutze deine Angaben nur, um dir zu antworten (Art. 6 Abs. 1 lit. b und f DSGVO), und lösche die Nachricht, wenn sie erledigt ist und keine Aufbewahrungspflicht besteht. Mehr dazu in der `,
            { text: 'Datenschutzerklärung von Cloudflare', href: 'https://www.cloudflare.com/de-de/privacypolicy/' },
            '.',
          ],
        ],
      },
      {
        heading: 'Links zu anderen Seiten',
        paragraphs: [
          ['Der Download, der Quellcode und die Versionen liegen auf GitHub, die Unterstützung läuft über Ko-fi oder GitHub Sponsors. Folgst du einem dieser Links, gilt dort die Datenschutzerklärung des jeweiligen Anbieters.'],
        ],
      },
      {
        heading: 'Deine Rechte',
        paragraphs: [
          [
            `Du hast das Recht auf Auskunft, Berichtigung, Löschung und Einschränkung der Verarbeitung, auf Datenübertragbarkeit und auf Widerspruch gegen eine Verarbeitung, die auf berechtigtem Interesse beruht (Art. 15 bis 21 DSGVO). Schreib dazu an ${email}. Du kannst dich außerdem bei einer Datenschutz-Aufsichtsbehörde beschweren, zum Beispiel beim `,
            { text: 'Landesbeauftragten für den Datenschutz und die Informationsfreiheit Baden-Württemberg', href: 'https://www.baden-wuerttemberg.datenschutz.de/' },
            '.',
          ],
        ],
      },
    ],
  },
  legal: {
    title: 'Impressum',
    metaTitle: 'Impressum, Tunero',
    description: 'Anbieterkennzeichnung für tunero.dev.',
    intro: [] satisfies Rich as Rich,
    operator: 'Angaben gemäß § 5 DDG',
    contact: 'Kontakt',
    email: 'E-Mail',
    responsible: 'Verantwortlich für den Inhalt nach § 18 Abs. 2 MStV',
  },
};

export default de;
